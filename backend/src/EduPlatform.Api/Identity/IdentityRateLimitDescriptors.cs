using System.Security.Claims;
using EduPlatform.Infrastructure.Identity;
using Microsoft.Extensions.Options;

namespace EduPlatform.Api.Identity;

/// <summary>
/// Identifies the already-bound request value used for the account/credential bucket.
/// The extractor is application-owned; request data cannot select limits or policy names.
/// </summary>
public sealed record IdentityRateLimitDescriptor(
    string ActionId,
    Func<EndpointFilterInvocationContext, string?> IdentifierExtractor,
    bool IsOtpIssuance = false,
    Func<EndpointFilterInvocationContext, string?>? OtpDestinationExtractor = null,
    bool IsPaymentCallback = false);

public static class IdentityRateLimitDescriptors
{
    public static IdentityRateLimitDescriptor StudentPhone(string actionId) =>
        new(actionId, context => FindRequest<IdentityEndpoints.RegisterStudentRequest>(context)?.PhoneNumberE164
            ?? FindRequest<IdentityEndpoints.VerifyStudentPhoneRequest>(context)?.PhoneNumberE164
            ?? FindRequest<IdentityEndpoints.SignInRequestCode>(context)?.PhoneNumberE164
            ?? FindRequest<IdentityEndpoints.SignInVerifyCode>(context)?.PhoneNumberE164
            ?? FindRequest<IdentityEndpoints.ChangeStudentPhoneRequestCode>(context)?.NewPhoneNumberE164
            ?? FindRequest<IdentityEndpoints.ConfirmStudentPhoneChangeRequest>(context)?.NewPhoneNumberE164);

    public static IdentityRateLimitDescriptor StudentOtpPhone(string actionId)
    {
        var descriptor = StudentPhone(actionId);
        return descriptor with { IsOtpIssuance = true };
    }

    public static IdentityRateLimitDescriptor StudentPhoneChangeOtp(string actionId)
    {
        var descriptor = StudentSubject(actionId);
        return descriptor with
        {
            IsOtpIssuance = true,
            OtpDestinationExtractor = context =>
                FindRequest<IdentityEndpoints.ChangeStudentPhoneRequestCode>(context)?.NewPhoneNumberE164
        };
    }

    public static IdentityRateLimitDescriptor TeacherPhone(string actionId) =>
        new(actionId, context => FindRequest<TeacherIdentityEndpoints.TeacherSignInRequestCode>(context)?.PhoneNumberE164
            ?? FindRequest<TeacherIdentityEndpoints.TeacherSignInVerifyCode>(context)?.PhoneNumberE164);

    public static IdentityRateLimitDescriptor TeacherOtpPhone(string actionId)
    {
        var descriptor = TeacherPhone(actionId);
        return descriptor with { IsOtpIssuance = true };
    }

    public static IdentityRateLimitDescriptor AdminUsername(string actionId) =>
        new(actionId, context =>
        {
            var username = FindRequest<AdminIdentityEndpoints.AdminSignInRequest>(context)?.Username
                ?? FindRequest<AdminIdentityEndpoints.AdminRecoverySignInRequest>(context)?.Username;
            return string.IsNullOrWhiteSpace(username) ? null : username.Trim().ToUpperInvariant();
        });

    public static IdentityRateLimitDescriptor RefreshCredential(string actionId) =>
        new(actionId, context =>
            FindRequest<IdentityEndpoints.RefreshSessionRequest>(context)?.RefreshToken
            ?? FindRequest<IdentityEndpoints.LogoutSessionRequest>(context)?.RefreshToken
            ?? FindRequest<TeacherIdentityEndpoints.TeacherRefreshSessionRequest>(context)?.RefreshToken
            ?? FindRequest<TeacherIdentityEndpoints.TeacherLogoutSessionRequest>(context)?.RefreshToken
            ?? FindRequest<AdminIdentityEndpoints.AdminRefreshSessionRequest>(context)?.RefreshToken
            ?? FindRequest<AdminIdentityEndpoints.AdminLogoutSessionRequest>(context)?.RefreshToken);

    public static IdentityRateLimitDescriptor StudentSubject(string actionId) =>
        new(actionId, context =>
        {
            var user = context.HttpContext.User;
            if (!string.Equals(user.FindFirstValue("account_type"), "student", StringComparison.Ordinal))
                return null;

            var subject = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
            return Guid.TryParse(subject, out var id) && id != Guid.Empty ? id.ToString("N") : null;
        });

    public static IdentityRateLimitDescriptor AdminSubject(string actionId) =>
        new(actionId, context =>
        {
            var user = context.HttpContext.User;
            if (!string.Equals(user.FindFirstValue("account_type"), "admin", StringComparison.Ordinal))
                return null;

            var subject = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
            return Guid.TryParse(subject, out var id) && id != Guid.Empty ? id.ToString("N") : null;
        });

    public static IdentityRateLimitDescriptor PaymentAttempt(string actionId) =>
        new(actionId, context =>
        {
            var attemptId = context.Arguments.OfType<Guid>().SingleOrDefault();
            return attemptId == Guid.Empty ? null : attemptId.ToString("N");
        }, IsPaymentCallback: true);

    private static T? FindRequest<T>(EndpointFilterInvocationContext context) where T : class =>
        context.Arguments.OfType<T>().SingleOrDefault();
}
