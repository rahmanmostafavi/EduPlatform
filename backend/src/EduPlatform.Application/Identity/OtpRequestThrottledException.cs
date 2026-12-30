namespace EduPlatform.Application.Identity;

public sealed class OtpRequestThrottledException : Exception
{
    public OtpRequestThrottledException() : base("An OTP was requested recently. Please wait before requesting another.") { }
}
