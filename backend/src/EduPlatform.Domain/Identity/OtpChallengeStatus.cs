namespace EduPlatform.Domain.Identity;

public enum OtpChallengeStatus
{
    PendingDelivery = 0,
    Active = 1,
    Consumed = 2,
    Failed = 3,
    Locked = 4
}
