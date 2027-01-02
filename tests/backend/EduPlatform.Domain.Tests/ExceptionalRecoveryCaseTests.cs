using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class ExceptionalRecoveryCaseTests
{
    private static readonly DateTimeOffset Submitted = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Student = Guid.NewGuid();
    private static readonly Guid Reviewer = Guid.NewGuid();
    private static readonly Guid Approver = Guid.NewGuid();

    private static ExceptionalRecoveryCase ApprovedCase()
    {
        var item = ExceptionalRecoveryCase.Submit(Student, "+989121234567", Submitted);
        item.StartReview(Reviewer, Submitted.AddHours(1));
        item.RecordReview("evidence-verified");
        item.Decide(Approver, "approve", Submitted.AddHours(2));
        return item;
    }

    [Fact]
    public void RetentionStartsOnlyWhenApprovedCaseIsCompleted()
    {
        var item = ApprovedCase();
        Assert.Null(item.ClosedAt);
        Assert.Null(item.RetentionDeadline);
        Assert.False(item.IsRetentionDue(Submitted.AddYears(6)));

        var closed = Submitted.AddDays(2);
        item.Complete(closed);

        Assert.Equal(closed, item.ClosedAt);
        Assert.Equal(closed.AddYears(5), item.RetentionDeadline);
        Assert.False(item.IsRetentionDue(closed.AddYears(5).AddTicks(-1)));
        Assert.True(item.IsRetentionDue(closed.AddYears(5)));
    }

    [Fact]
    public void RejectedCaseRetentionStartsWhenItIsClosed()
    {
        var item = ExceptionalRecoveryCase.Submit(Student, "+989121234567", Submitted);
        item.StartReview(Reviewer, Submitted.AddMinutes(1));
        item.RecordReview("insufficient-evidence");
        item.Decide(Approver, "reject", Submitted.AddHours(1));

        Assert.Null(item.RetentionDeadline);
        var closed = Submitted.AddDays(1);
        item.CloseRejected(closed);

        Assert.Equal(closed.AddYears(5), item.RetentionDeadline);
        Assert.Equal(ExceptionalRecoveryStatus.Closed, item.Status);
    }

    [Fact]
    public void ReviewerCannotOverwriteRecordedRecommendation()
    {
        var item = ExceptionalRecoveryCase.Submit(Student, "+989121234567", Submitted);
        item.StartReview(Reviewer, Submitted.AddMinutes(1));
        item.RecordReview("insufficient-evidence");

        Assert.Throws<InvalidOperationException>(() => item.RecordReview("evidence-verified"));
        Assert.Equal("insufficient-evidence", item.ReviewDecisionCode);
        Assert.Null(item.ApproverAdminAccountId);
        Assert.Equal(ExceptionalRecoveryStatus.UnderReview, item.Status);
    }


    [Fact]
    public void FinalDecisionMustMatchTheImmutableEvidenceRecommendation()
    {
        var item = ExceptionalRecoveryCase.Submit(Student, "+989121234567", Submitted);
        item.StartReview(Reviewer, Submitted.AddMinutes(1));
        item.RecordReview("evidence-verified");

        Assert.Throws<InvalidOperationException>(() =>
            item.Decide(Approver, "reject", Submitted.AddHours(1)));

        Assert.Equal(ExceptionalRecoveryStatus.UnderReview, item.Status);
        Assert.Null(item.ApproverAdminAccountId);
        Assert.Null(item.FinalDecisionAt);
    }

    [Fact]
    public void ReviewerCannotApproveOwnReview()
    {
        var item = ExceptionalRecoveryCase.Submit(Student, "+989121234567", Submitted);
        item.StartReview(Reviewer, Submitted.AddMinutes(1));
        item.RecordReview("evidence-verified");

        Assert.Throws<InvalidOperationException>(() => item.Decide(Reviewer, "approve", Submitted.AddHours(1)));
    }


    [Theory]
    [InlineData("unknown")]
    [InlineData("APPROVE")]
    [InlineData("reject-case")]
    public void FinalDecisionRejectsAnyCodeOutsideTheExplicitAllowlist(string decisionCode)
    {
        var item = ExceptionalRecoveryCase.Submit(Student, "+989121234567", Submitted);
        item.StartReview(Reviewer, Submitted.AddMinutes(1));
        item.RecordReview("evidence-verified");

        Assert.Throws<ArgumentException>(() =>
            item.Decide(Approver, decisionCode, Submitted.AddHours(1)));

        Assert.Equal(ExceptionalRecoveryStatus.UnderReview, item.Status);
        Assert.Null(item.ApproverAdminAccountId);
        Assert.Null(item.FinalDecisionAt);
        Assert.Null(item.FinalDecisionCode);
    }

    [Fact]
    public void LegalHoldPausesDueRetentionWithoutResettingDeadline()
    {
        var item = ApprovedCase();
        var closed = Submitted.AddDays(1);
        item.Complete(closed);
        var deadline = item.RetentionDeadline;

        item.PlaceLegalHold(Approver, "legal-case-2027-01", deadline!.Value.AddDays(1));
        Assert.False(item.IsRetentionDue(deadline.Value.AddDays(30)));

        item.ReleaseLegalHold(Approver, deadline.Value.AddDays(60));
        Assert.Equal(deadline, item.RetentionDeadline);
        Assert.True(item.IsRetentionDue(deadline.Value.AddDays(60)));
    }

    [Fact]
    public void LegalHoldCanBeReplacedAfterReleaseWithoutRetainingStaleReleaseState()
    {
        var item = ApprovedCase();
        var closed = Submitted.AddDays(1);
        item.Complete(closed);

        var firstPlacedAt = closed.AddDays(1);
        item.PlaceLegalHold(Approver, "legal-case-first", firstPlacedAt);
        var firstReleasedAt = firstPlacedAt.AddDays(1);
        item.ReleaseLegalHold(Approver, firstReleasedAt);

        var secondPlacedAt = firstReleasedAt.AddDays(1);
        item.PlaceLegalHold(Reviewer, "legal-case-second", secondPlacedAt);

        Assert.True(item.IsUnderLegalHold);
        Assert.Equal("legal-case-second", item.LegalHoldReference);
        Assert.Equal(secondPlacedAt, item.LegalHoldPlacedAt);
        Assert.Equal(Reviewer, item.LegalHoldPlacedByAdminAccountId);
        Assert.Null(item.LegalHoldReleasedAt);
        Assert.Null(item.LegalHoldReleasedByAdminAccountId);
    }

    [Fact]
    public void MarkDeletedErasesEveryCryptographicMaterialAndIsIdempotent()
    {
        var captured = ExceptionalRecoveryEvidence.Create(
            Guid.NewGuid(), RecoveryEvidenceCategory.PaymentLedger, "payment", "p-erase",
            Submitted, new byte[32], new byte[24], new byte[12], new byte[16], "kms-v1");
        var deletedAt = Submitted.AddYears(5);

        captured.MarkDeleted(deletedAt);
        captured.MarkDeleted(deletedAt.AddDays(1));

        Assert.Equal(deletedAt, captured.DeletedAt);
        Assert.Empty(captured.Sha256Digest);
        Assert.Empty(captured.EncryptedSnapshot);
        Assert.Empty(captured.Nonce);
        Assert.Empty(captured.AuthenticationTag);
        Assert.Empty(captured.EncryptionKeyId);
        Assert.Equal("payment", captured.SourceType);
        Assert.Equal("p-erase", captured.SourceRecordId);
    }

    [Fact]
    public void EvidenceRejectsMalformedEncryptionEnvelope()
    {
        Assert.Throws<ArgumentException>(() => ExceptionalRecoveryEvidence.Create(
            Guid.NewGuid(), RecoveryEvidenceCategory.PaymentLedger, "payment", "p-1",
            Submitted, new byte[31], new byte[16], new byte[12], new byte[16], "kms-v1"));
    }
}
