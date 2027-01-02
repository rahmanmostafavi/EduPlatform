namespace EduPlatform.Api.Identity;

/// <summary>
/// Bounded, deployment-configurable limits for identity API traffic and OTP issuance.
/// Request payloads cannot select or override these values.
/// </summary>
public sealed class IdentityRateLimitOptions
{
    public int NetworkWindowSeconds { get; set; } = 60;
    public int NetworkPermitLimit { get; set; } = 60;
    public int IdentifierWindowSeconds { get; set; } = 300;
    public int IdentifierPermitLimit { get; set; } = 5;
    public int ActionWindowSeconds { get; set; } = 60;
    public int ActionPermitLimit { get; set; } = 10;
    public int GlobalWindowSeconds { get; set; } = 60;
    public int GlobalPermitLimit { get; set; } = 300;

    // Payment callbacks have a separate action bucket so gateway traffic can be
    // tuned independently of interactive identity endpoints. Defaults preserve
    // the previous effective callback limit until deployment-specific capacity
    // has been established from provider retry behavior and measured traffic.
    public int PaymentCallbackWindowSeconds { get; set; } = 60;
    public int PaymentCallbackPermitLimit { get; set; } = 10;

    // Additional quotas apply only to endpoints that can initiate SMS delivery.
    public int OtpPhoneHourPermitLimit { get; set; } = 5;
    public int OtpPhoneDayPermitLimit { get; set; } = 10;
    // Counts issuance operations. Phone-change requests can deliver two SMS,
    // so this caps worst-case daily OTP SMS spend at twice this value.
    public int OtpGlobalDayRequestLimit { get; set; } = 500;

    public bool IsValid =>
        IsValidWindow(NetworkWindowSeconds) &&
        IsValidLimit(NetworkPermitLimit) &&
        IsValidWindow(IdentifierWindowSeconds) &&
        IsValidLimit(IdentifierPermitLimit) &&
        IsValidWindow(ActionWindowSeconds) &&
        IsValidLimit(ActionPermitLimit) &&
        IsValidWindow(GlobalWindowSeconds) &&
        IsValidLimit(GlobalPermitLimit) &&
        IsValidWindow(PaymentCallbackWindowSeconds) &&
        IsValidLimit(PaymentCallbackPermitLimit) &&
        IsValidLimit(OtpPhoneHourPermitLimit) &&
        IsValidLimit(OtpPhoneDayPermitLimit) &&
        IsValidLimit(OtpGlobalDayRequestLimit);

    private static bool IsValidWindow(int value) => value is >= 1 and <= 86400;
    private static bool IsValidLimit(int value) => value is >= 1 and <= 1_000_000;
}
