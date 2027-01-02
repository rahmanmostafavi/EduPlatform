using System.Text.RegularExpressions;

namespace EduPlatform.Domain.Identity;

/// <summary>Represents a student account and its phone-verification lifecycle.</summary>
public sealed class StudentAccount
{
    private static readonly Regex IranianMobileE164Pattern = new("^\\+989\\d{9}$", RegexOptions.CultureInvariant);
    private StudentAccount(Guid id, string phoneNumberE164, DateTimeOffset createdAt)
    {
        Id = id; PhoneNumberE164 = phoneNumberE164; CreatedAt = createdAt;
        Status = StudentAccountStatus.PendingVerification;
    }
    public Guid Id { get; }
    public string PhoneNumberE164 { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public StudentAccountStatus Status { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }
    public static StudentAccount Create(string phoneNumberE164, DateTimeOffset createdAt)
    {
        ValidatePhoneNumber(phoneNumberE164);
        return new StudentAccount(Guid.NewGuid(), phoneNumberE164, createdAt);
    }
    public void VerifyPhone()
    {
        if (Status != StudentAccountStatus.PendingVerification) throw new InvalidOperationException("Only accounts pending verification can be activated.");
        Status = StudentAccountStatus.Active;
    }
    public void ChangePhoneNumber(string phoneNumberE164)
    {
        ValidatePhoneNumber(phoneNumberE164);
        if (Status != StudentAccountStatus.Active) throw new InvalidOperationException("Only active student accounts can change their phone number.");
        if (string.Equals(PhoneNumberE164, phoneNumberE164, StringComparison.Ordinal)) throw new ArgumentException("The new phone number must differ from the current phone number.", nameof(phoneNumberE164));
        PhoneNumberE164 = phoneNumberE164;
    }
    public void MarkDeleted(DateTimeOffset deletedAt)
    {
        if (Status != StudentAccountStatus.Active) throw new InvalidOperationException("Only active student accounts can be deleted.");
        if (deletedAt < CreatedAt) throw new ArgumentOutOfRangeException(nameof(deletedAt));
        Status = StudentAccountStatus.Deleted;
        DeletedAt = deletedAt;
    }
    public void Suspend()
    {
        if (Status == StudentAccountStatus.Deleted)
            throw new InvalidOperationException("Deleted student accounts cannot change lifecycle state.");
        if (Status == StudentAccountStatus.Suspended) return;
        Status = StudentAccountStatus.Suspended;
    }
    private static void ValidatePhoneNumber(string phoneNumberE164)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberE164);
        if (!IranianMobileE164Pattern.IsMatch(phoneNumberE164))
            throw new ArgumentException("Phone number must be an Iranian mobile number in E.164 format (+989xxxxxxxxx).", nameof(phoneNumberE164));
    }
}
