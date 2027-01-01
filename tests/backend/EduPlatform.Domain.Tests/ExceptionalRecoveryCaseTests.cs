using EduPlatform.Domain.Identity;
using Xunit;

namespace EduPlatform.Domain.Tests;

public sealed class ExceptionalRecoveryLegalHoldHistoryTests
{
    [Fact]
    public void HoldHistoryRecordsEveryPlacementAndReleaseWithoutOverwritingPriorEvents()
    {
        var caseId = Guid.NewGuid();
        var firstAdmin = Guid.NewGuid();
        var secondAdmin = Guid.NewGuid();
        var placedAt = new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var releasedAt = placedAt.AddDays(2);
        var placedAgainAt = releasedAt.AddDays(3);

        var firstPlacement = ExceptionalRecoveryLegalHoldEvent.Place(caseId, firstAdmin, "legal-reference-001", placedAt);
        var release = ExceptionalRecoveryLegalHoldEvent.Release(caseId, secondAdmin, releasedAt);
        var secondPlacement = ExceptionalRecoveryLegalHoldEvent.Place(caseId, firstAdmin, "legal-reference-002", placedAgainAt);

        Assert.Equal(ExceptionalRecoveryLegalHoldAction.Placed, firstPlacement.Action);
        Assert.Equal("legal-reference-001", firstPlacement.Reference);
        Assert.Equal(ExceptionalRecoveryLegalHoldAction.Released, release.Action);
        Assert.Null(release.Reference);
        Assert.Equal(ExceptionalRecoveryLegalHoldAction.Placed, secondPlacement.Action);
        Assert.Equal("legal-reference-002", secondPlacement.Reference);
        Assert.NotEqual(firstPlacement.Id, secondPlacement.Id);
        Assert.Equal(caseId, firstPlacement.CaseId);
        Assert.Equal(caseId, release.CaseId);
        Assert.Equal(caseId, secondPlacement.CaseId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void PlacementRequiresLegalReference(string reference)
    {
        Assert.Throws<ArgumentException>(() => ExceptionalRecoveryLegalHoldEvent.Place(Guid.NewGuid(), Guid.NewGuid(), reference, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void HoldHistoryRejectsMissingActorsAndOversizedReferences()
    {
        Assert.Throws<ArgumentException>(() => ExceptionalRecoveryLegalHoldEvent.Release(Guid.NewGuid(), Guid.Empty, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => ExceptionalRecoveryLegalHoldEvent.Place(Guid.NewGuid(), Guid.NewGuid(), new string('x', 161), DateTimeOffset.UtcNow));
    }
}
