namespace EduPlatform.Domain.Identity;

public enum AdminAccountStatus
{
    PendingMfaEnrollment = 1,
    Active = 2,
    Suspended = 3,
    Disabled = 4
}
