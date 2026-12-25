using System.Text.RegularExpressions;

namespace EduPlatform.Domain.Identity;

/// <summary>
/// Independent teacher authentication identity. Its identifier is the associated public profile ID;
/// legacy profiles may exist without an account.
/// </summary>
public sealed class TeacherAccount
{
    private static readonly Regex IranianMobileE164Pattern = new("^\\+989\\d{9}$", RegexOptions.CultureInvariant);

    private TeacherAccount() { }

    private TeacherAccount(Guid id, string phoneNumberE164, DateTimeOffset createdAt)
    {
        Id = id;
        PhoneNumberE164 = phoneNumberE164;
        CreatedAt = createdAt;
        Status = TeacherAccountStatus.PendingVerification;
    }

    public Guid Id { get; private set; }
    public string PhoneNumberE164 { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public TeacherAccountStatus Status { get; private set; }

    public static TeacherAccount Create(Guid teacherProfileId, string phoneNumberE164, DateTimeOffset createdAt)
    {
        if (teacherProfileId == Guid.Empty)
            throw new ArgumentException("A teacher profile identifier is required.", nameof(teacherProfileId));
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberE164);

        if (!IranianMobileE164Pattern.IsMatch(phoneNumberE164))
            throw new ArgumentException("Phone number must be an Iranian mobile number in E.164 format (+989xxxxxxxxx).", nameof(phoneNumberE164));

        return new TeacherAccount(teacherProfileId, phoneNumberE164, createdAt);
    }

    public void VerifyPhone()
    {
        if (Status != TeacherAccountStatus.PendingVerification)
            throw new InvalidOperationException("Only accounts pending verification can be activated.");

        Status = TeacherAccountStatus.Active;
    }

    public void Suspend()
    {
        Status = TeacherAccountStatus.Suspended;
    }
}
