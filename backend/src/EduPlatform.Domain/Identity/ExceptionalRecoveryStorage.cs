namespace EduPlatform.Domain.Identity;

public enum ExceptionalRecoveryStatus { Submitted=1, UnderReview=2, Rejected=3, Approved=4, Completed=5, Closed=6 }
public enum RecoveryEvidenceCategory { PaymentLedger=1, PurchaseRecord=2, SessionHistory=3, SecurityEvent=4 }
public enum RecoveryEvidenceAction { View=1, Verify=2, Export=3, Delete=4, HoldPlaced=5, HoldReleased=6, Decision=7, Capture=8 }

/// <summary>Privacy-minimized exceptional recovery case. Student identity documents are prohibited.</summary>
public sealed class ExceptionalRecoveryCase
{
    private ExceptionalRecoveryCase() { }
    public Guid Id { get; private set; }
    public Guid StudentAccountId { get; private set; }
    public string ProposedPhoneNumberE164 { get; private set; } = "";
    public ExceptionalRecoveryStatus Status { get; private set; }
    public DateTimeOffset SubmittedAt { get; private set; }
    public Guid? ReviewerAdminAccountId { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public string? ReviewDecisionCode { get; private set; }
    public Guid? ApproverAdminAccountId { get; private set; }
    public DateTimeOffset? FinalDecisionAt { get; private set; }
    public string? FinalDecisionCode { get; private set; }
    public DateTimeOffset? RetentionDeadline { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public bool IsUnderLegalHold { get; private set; }
    public string? LegalHoldReference { get; private set; }
    public DateTimeOffset? LegalHoldPlacedAt { get; private set; }
    public Guid? LegalHoldPlacedByAdminAccountId { get; private set; }
    public DateTimeOffset? LegalHoldReleasedAt { get; private set; }
    public Guid? LegalHoldReleasedByAdminAccountId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static ExceptionalRecoveryCase Submit(Guid accountId,string phone,DateTimeOffset at)
    {
        if(accountId==Guid.Empty) throw new ArgumentException("Account is required.",nameof(accountId));
        ArgumentException.ThrowIfNullOrWhiteSpace(phone);
        if(phone.Length!=13 || !phone.StartsWith("+989",StringComparison.Ordinal) || phone[4..].Any(c=>c is <'0' or >'9')) throw new ArgumentException("Invalid Iranian E.164 mobile.",nameof(phone));
        return new(){Id=Guid.NewGuid(),StudentAccountId=accountId,ProposedPhoneNumberE164=phone,SubmittedAt=at,Status=ExceptionalRecoveryStatus.Submitted};
    }
    public void StartReview(Guid admin,DateTimeOffset at)
    {
        if(admin==Guid.Empty || Status!=ExceptionalRecoveryStatus.Submitted || at<SubmittedAt) throw new InvalidOperationException("Invalid review transition.");
        ReviewerAdminAccountId=admin;ReviewedAt=at;Status=ExceptionalRecoveryStatus.UnderReview;
    }
    public void RecordReview(string code)
    {
        if (Status != ExceptionalRecoveryStatus.UnderReview || ReviewDecisionCode is not null)
            throw new InvalidOperationException("The review is not open for a new recommendation.");
        ReviewDecisionCode = Code(code);
    }
    public void Decide(Guid approver,string code,DateTimeOffset at)
    {
        var decisionCode = Code(code);
        if (decisionCode is not ("approve" or "reject"))
            throw new ArgumentException("Final decision must be approve or reject.", nameof(code));
        var recommendationMatchesDecision =
            decisionCode == "approve" && ReviewDecisionCode == "evidence-verified" ||
            decisionCode == "reject" && ReviewDecisionCode == "insufficient-evidence";
        if (approver == Guid.Empty || approver == ReviewerAdminAccountId ||
            Status != ExceptionalRecoveryStatus.UnderReview || !recommendationMatchesDecision ||
            at < ReviewedAt)
            throw new InvalidOperationException("The independent final decision must match the recorded evidence recommendation.");
        FinalDecisionCode=decisionCode;ApproverAdminAccountId=approver;FinalDecisionAt=at;
        Status=decisionCode=="approve"?ExceptionalRecoveryStatus.Approved:ExceptionalRecoveryStatus.Rejected;
    }
    public void Complete(DateTimeOffset at)
    {
        if(Status!=ExceptionalRecoveryStatus.Approved || at<FinalDecisionAt) throw new InvalidOperationException("Only approved cases can be completed.");
        Close(at,ExceptionalRecoveryStatus.Completed);
    }
    public void CloseRejected(DateTimeOffset at)
    {
        if(Status!=ExceptionalRecoveryStatus.Rejected || at<FinalDecisionAt) throw new InvalidOperationException("Only rejected cases can be closed.");
        Close(at,ExceptionalRecoveryStatus.Closed);
    }
    private void Close(DateTimeOffset at,ExceptionalRecoveryStatus finalStatus)
    {
        ClosedAt=at;RetentionDeadline=at.AddYears(5);Status=finalStatus;
    }
    public void PlaceLegalHold(Guid admin,string reference,DateTimeOffset at)
    {
        if(admin==Guid.Empty || ClosedAt is null || at<ClosedAt || IsUnderLegalHold) throw new InvalidOperationException("Legal hold cannot be placed.");
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);if(reference.Length>160)throw new ArgumentOutOfRangeException(nameof(reference));
        IsUnderLegalHold=true;LegalHoldReference=reference.Trim();LegalHoldPlacedAt=at;LegalHoldPlacedByAdminAccountId=admin;LegalHoldReleasedAt=null;LegalHoldReleasedByAdminAccountId=null;
    }
    public void ReleaseLegalHold(Guid admin,DateTimeOffset at)
    {
        if(admin==Guid.Empty || !IsUnderLegalHold || at<LegalHoldPlacedAt)throw new InvalidOperationException("No active legal hold.");
        IsUnderLegalHold=false;LegalHoldReleasedAt=at;LegalHoldReleasedByAdminAccountId=admin;
    }
    public bool IsRetentionDue(DateTimeOffset now)=>ClosedAt is not null && RetentionDeadline is not null && RetentionDeadline<=now && !IsUnderLegalHold;
    private static string Code(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if(value.Length>40 || value.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='-'&&c!='_'))throw new ArgumentException("Invalid decision code.",nameof(value));
        return value;
    }
}

/// <summary>Encrypted minimal evidence snapshot. Never store OTPs, credentials, or identity documents.</summary>
public sealed class ExceptionalRecoveryEvidence
{
    private ExceptionalRecoveryEvidence() { }
    public Guid Id { get; private set; }
    public Guid CaseId { get; private set; }
    public RecoveryEvidenceCategory Category { get; private set; }
    public string SourceType { get; private set; } = "";
    public string SourceRecordId { get; private set; } = "";
    public DateTimeOffset CapturedAt { get; private set; }
    public byte[] Sha256Digest { get; private set; } = [];
    public byte[] EncryptedSnapshot { get; private set; } = [];
    public byte[] Nonce { get; private set; } = [];
    public byte[] AuthenticationTag { get; private set; } = [];
    public string EncryptionKeyId { get; private set; } = "";
    public DateTimeOffset? DeletedAt { get; private set; }
    public static ExceptionalRecoveryEvidence Create(Guid caseId,RecoveryEvidenceCategory category,string sourceType,string sourceId,DateTimeOffset captured,byte[] digest,byte[] ciphertext,byte[] nonce,byte[] tag,string keyId)
    {
        if(caseId==Guid.Empty||!Enum.IsDefined(category))throw new ArgumentException("Invalid case/category.");
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceType);ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);ArgumentException.ThrowIfNullOrWhiteSpace(keyId);
        if(sourceType.Length>40||sourceId.Length>128||keyId.Length>80||digest.Length!=32||ciphertext.Length is 0 or >1048576||nonce.Length!=12||tag.Length!=16)throw new ArgumentException("Invalid encrypted evidence envelope.");
        return new(){Id=Guid.NewGuid(),CaseId=caseId,Category=category,SourceType=sourceType,SourceRecordId=sourceId,CapturedAt=captured,Sha256Digest=digest.ToArray(),EncryptedSnapshot=ciphertext.ToArray(),Nonce=nonce.ToArray(),AuthenticationTag=tag.ToArray(),EncryptionKeyId=keyId};
    }
    public void MarkDeleted(DateTimeOffset at)
    {
        if (DeletedAt is not null) return;
        DeletedAt = at;
        Sha256Digest = [];
        EncryptedSnapshot = [];
        Nonce = [];
        AuthenticationTag = [];
        EncryptionKeyId = "";
    }
}

/// <summary>Append-only metadata for evidence access; contains no evidence payload.</summary>
public sealed class ExceptionalRecoveryEvidenceAccess
{
    private ExceptionalRecoveryEvidenceAccess(){}
    public Guid Id{get;private set;}
    public Guid CaseId{get;private set;}
    public Guid? EvidenceId{get;private set;}
    public Guid? ActorAdminAccountId{get;private set;}
    public bool IsSystemActor{get;private set;}
    public RecoveryEvidenceAction Action{get;private set;}
    public DateTimeOffset OccurredAt{get;private set;}
    public bool Succeeded{get;private set;}
    public string CorrelationId{get;private set;}="";
    public static ExceptionalRecoveryEvidenceAccess Create(Guid caseId,Guid? evidenceId,Guid actor,RecoveryEvidenceAction action,DateTimeOffset at,bool succeeded,string correlation)
    {
        if(caseId==Guid.Empty||actor==Guid.Empty||!Enum.IsDefined(action))throw new ArgumentException("Invalid audit identity/action.");
        ArgumentException.ThrowIfNullOrWhiteSpace(correlation);if(correlation.Length>80)throw new ArgumentOutOfRangeException(nameof(correlation));
        return new(){Id=Guid.NewGuid(),CaseId=caseId,EvidenceId=evidenceId,ActorAdminAccountId=actor,IsSystemActor=false,Action=action,OccurredAt=at,Succeeded=succeeded,CorrelationId=correlation};
    }
    public static ExceptionalRecoveryEvidenceAccess CreateSystem(Guid caseId, Guid? evidenceId, RecoveryEvidenceAction action, DateTimeOffset at, string correlation)
    {
        if (caseId == Guid.Empty || !Enum.IsDefined(action)) throw new ArgumentException("Invalid audit identity/action.");
        ArgumentException.ThrowIfNullOrWhiteSpace(correlation);
        if (correlation.Length > 80) throw new ArgumentOutOfRangeException(nameof(correlation));
        return new() { Id = Guid.NewGuid(), CaseId = caseId, EvidenceId = evidenceId, ActorAdminAccountId = null, IsSystemActor = true, Action = action, OccurredAt = at, Succeeded = true, CorrelationId = correlation };
    }
}


/// <summary>Append-only record of every legal-hold placement and release for a recovery case.</summary>
public enum ExceptionalRecoveryLegalHoldAction { Placed=1, Released=2 }
public sealed class ExceptionalRecoveryLegalHoldEvent
{
    private ExceptionalRecoveryLegalHoldEvent() { }
    public Guid Id { get; private set; }
    public Guid CaseId { get; private set; }
    public Guid ActorAdminAccountId { get; private set; }
    public ExceptionalRecoveryLegalHoldAction Action { get; private set; }
    public string? Reference { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    public static ExceptionalRecoveryLegalHoldEvent Place(Guid caseId, Guid adminId, string reference, DateTimeOffset at)
    {
        if (string.IsNullOrWhiteSpace(reference) || reference.Length > 160)
            throw new ArgumentException("A bounded legal basis reference is required.", nameof(reference));
        return Create(caseId, adminId, ExceptionalRecoveryLegalHoldAction.Placed, reference.Trim(), at);
    }

    public static ExceptionalRecoveryLegalHoldEvent Release(Guid caseId, Guid adminId, DateTimeOffset at) =>
        Create(caseId, adminId, ExceptionalRecoveryLegalHoldAction.Released, null, at);

    private static ExceptionalRecoveryLegalHoldEvent Create(Guid caseId, Guid adminId, ExceptionalRecoveryLegalHoldAction action, string? reference, DateTimeOffset at)
    {
        if (caseId == Guid.Empty || adminId == Guid.Empty || !Enum.IsDefined(action))
            throw new ArgumentException("A valid case, administrator and action are required.");
        return new() { Id = Guid.NewGuid(), CaseId = caseId, ActorAdminAccountId = adminId, Action = action, Reference = reference, OccurredAt = at };
    }
}
