using System.Text.RegularExpressions;

namespace EduPlatform.Domain.Identity;

/// <summary>Represents a student account and its phone-verification lifecycle.</summary>
public sealed class StudentAccount
{
    private static readonly Regex IranianMobileE164Pattern = new("^\\+989\\d{9}$", RegexOptions.CultureInvariant);

    private StudentAccount(Guid id, string phoneNumberE164, DateTimeOffset createdAt)
    {
        Id = id;
        PhoneNumberE164 = phoneNumberE164;
        CreatedAt = createdAt;
        Status = StudentAccountStatus.PendingVerification;
    }

    public Guid Id { get; }
    public string PhoneNumberE164 { get; }
    public DateTimeOffset CreatedAt { get; }
    public StudentAccountStatus Status { get; private set; }

    public static StudentAccount Create(string phoneNumberE164, DateTimeOffset createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberE164);

        if (!IranianMobileE164Pattern.IsMatch(phoneNumberE164))
        {
            throw new ArgumentException("Phone number must be an Iranian mobile number in E.164 format (+989xxxxxxxxx).", nameof(phoneNumberE164));
        }

        return new StudentAccount(Guid.NewGuid(), phoneNumberE164, createdAt);
    }

    public void VerifyPhone()
    {
        if (Status != StudentAccountStatus.PendingVerification)
        {
            throw new InvalidOperationException("Only accounts pending verification can be activated.");
        }

        Status = StudentAccountStatus.Active;
    }

    public void Suspend()
    {
        if (Status == StudentAccountStatus.Suspended)
        {
            return;
        }

        Status = StudentAccountStatus.Suspended;
    }
}
