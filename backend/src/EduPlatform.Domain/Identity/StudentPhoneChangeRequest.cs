namespace EduPlatform.Domain.Identity;

/// <summary>
/// A persisted, time-bounded security operation to change a student's sign-in phone.
/// The current account phone remains authoritative until this request is completed.
/// </summary>
public sealed class StudentPhoneChangeRequest
{
    private StudentPhoneChangeRequest() { }

    private StudentPhoneChangeRequest(
        Guid id,
        Guid studentAccountId,
        string currentPhoneNumberE164,
        string newPhoneNumberE164,
        Guid initiatingSessionId,
        string? deviceLabel,
        DateTimeOffset requestedAt,
        DateTimeOffset expiresAt)
    {
        Id = id;
        StudentAccountId = studentAccountId;
        CurrentPhoneNumberE164 = currentPhoneNumberE164;
        NewPhoneNumberE164 = newPhoneNumberE164;
        InitiatingSessionId = initiatingSessionId;
        DeviceLabel = deviceLabel;
        RequestedAt = requestedAt;
        ExpiresAt = expiresAt;
        Status = StudentPhoneChangeRequestStatus.Pending;
    }

    public Guid Id { get; private set; }
    public Guid StudentAccountId { get; private set; }
    public string CurrentPhoneNumberE164 { get; private set; } = string.Empty;
    public string NewPhoneNumberE164 { get; private set; } = string.Empty;
    public Guid InitiatingSessionId { get; private set; }
    public string? DeviceLabel { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public StudentPhoneChangeRequestStatus Status { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }

    public static StudentPhoneChangeRequest Create(
        Guid studentAccountId,
        string currentPhoneNumberE164,
        string newPhoneNumberE164,
        Guid initiatingSessionId,
        string? deviceLabel,
        DateTimeOffset requestedAt,
        DateTimeOffset expiresAt)
    {
        if (studentAccountId == Guid.Empty)
            throw new ArgumentException("Student account ID is required.", nameof(studentAccountId));
        if (initiatingSessionId == Guid.Empty)
            throw new ArgumentException("Initiating session ID is required.", nameof(initiatingSessionId));
        ValidatePhone(currentPhoneNumberE164, nameof(currentPhoneNumberE164));
        ValidatePhone(newPhoneNumberE164, nameof(newPhoneNumberE164));
        if (string.Equals(currentPhoneNumberE164, newPhoneNumberE164, StringComparison.Ordinal))
            throw new ArgumentException("New phone number must differ from the current phone number.", nameof(newPhoneNumberE164));
        if (deviceLabel?.Length > 120)
            throw new ArgumentOutOfRangeException(nameof(deviceLabel));
        if (expiresAt <= requestedAt)
            throw new ArgumentOutOfRangeException(nameof(expiresAt));

        return new StudentPhoneChangeRequest(Guid.NewGuid(), studentAccountId,
            currentPhoneNumberE164, newPhoneNumberE164, initiatingSessionId,
            string.IsNullOrWhiteSpace(deviceLabel) ? null : deviceLabel.Trim(), requestedAt, expiresAt);
    }

    public bool IsPendingAt(DateTimeOffset now) =>
        Status == StudentPhoneChangeRequestStatus.Pending && ExpiresAt > now;

    public void Reject(DateTimeOffset rejectedAt) => Resolve(
        StudentPhoneChangeRequestStatus.Rejected, rejectedAt, requireExpired: false);

    public void Cancel(DateTimeOffset cancelledAt) => Resolve(
        StudentPhoneChangeRequestStatus.Cancelled, cancelledAt, requireExpired: false);

    public void Expire(DateTimeOffset expiredAt)
    {
        if (expiredAt < ExpiresAt)
            throw new InvalidOperationException("A phone-change request cannot expire before its expiry time.");
        Resolve(StudentPhoneChangeRequestStatus.Expired, expiredAt, requireExpired: true);
    }

    public void Complete(DateTimeOffset completedAt)
    {
        if (completedAt >= ExpiresAt)
            throw new InvalidOperationException("An expired phone-change request cannot be completed.");
        Resolve(StudentPhoneChangeRequestStatus.Completed, completedAt, requireExpired: false);
    }

    private void Resolve(StudentPhoneChangeRequestStatus status, DateTimeOffset resolvedAt, bool requireExpired)
    {
        if (Status != StudentPhoneChangeRequestStatus.Pending)
            throw new InvalidOperationException("Only pending phone-change requests can be resolved.");
        if (resolvedAt < RequestedAt)
            throw new ArgumentOutOfRangeException(nameof(resolvedAt));
        if (!requireExpired && resolvedAt >= ExpiresAt &&
            status is StudentPhoneChangeRequestStatus.Rejected or StudentPhoneChangeRequestStatus.Cancelled)
            throw new InvalidOperationException("An expired request must be expired, not rejected or cancelled.");
        Status = status;
        ResolvedAt = resolvedAt;
    }

    private static void ValidatePhone(string phoneNumberE164, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberE164, parameterName);
        if (phoneNumberE164.Length != 13 || !phoneNumberE164.StartsWith("+989", StringComparison.Ordinal) ||
            phoneNumberE164[4..].Any(character => character is < '0' or > '9'))
            throw new ArgumentException("Phone number must be an Iranian mobile number in E.164 format.", parameterName);
    }
}
