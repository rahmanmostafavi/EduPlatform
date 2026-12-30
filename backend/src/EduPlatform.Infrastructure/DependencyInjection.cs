using EduPlatform.Application.Identity;
using EduPlatform.Application.Content;
using EduPlatform.Application.Commerce;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using EduPlatform.Infrastructure.Commerce;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EduPlatform.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddEduPlatformInfrastructure(
        this IServiceCollection services,
        string sqlServerConnectionString,
        string? otpHmacKeyBase64 = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sqlServerConnectionString);
        services.AddDbContext<EduPlatformDbContext>(options => options.UseSqlServer(sqlServerConnectionString));
        services.TryAddSingleton<IOneTimePasswordDelivery, UnconfiguredOneTimePasswordDelivery>();
        services.AddSingleton<IIdentityRateLimitStore, IdentityRateLimitStore>();
        services.AddHostedService<IdentityRateLimitCounterCleanupWorker>();
        services.AddScoped<ICourseRepository, CourseRepository>();
        services.AddScoped<ICourseCatalogRepository, CourseCatalogRepository>();
        services.AddScoped<CourseCatalogService>();
        services.AddScoped<CourseManagementService>();
        services.AddScoped<ICoursePurchaseRepository, CoursePurchaseRepository>();
        services.AddScoped<ICoursePaymentConfirmationRepository, CoursePaymentConfirmationRepository>();
        services.AddScoped<ConfirmCoursePaymentService>();
        services.AddScoped<IPaymentAttemptRepository, PaymentAttemptRepository>();
        services.AddScoped<StartCoursePaymentService>();
        services.AddHostedService<PaymentAttemptExpiryWorker>();
        services.AddHostedService<PaymentAttemptReconciliationWorker>();
        services.AddScoped<TeacherProfileRepository>();
        services.AddScoped<ITeacherProfileRepository>(provider => provider.GetRequiredService<TeacherProfileRepository>());
        services.AddScoped<ITeacherProfileManagementRepository>(provider => provider.GetRequiredService<TeacherProfileRepository>());
        services.AddScoped<UpdateTeacherProfileService>();
        services.AddScoped<ITeacherAccountRepository, TeacherAccountRepository>();
        services.AddScoped<ITeacherSessionRepository, TeacherSessionRepository>();
        services.AddScoped<GetPublicTeacherProfileService>();
        services.AddScoped<IStudentAccountRepository, StudentAccountRepository>();
        services.AddScoped<IStudentSessionRepository, StudentSessionRepository>();
        services.AddScoped<ISecurityAuditRepository, SecurityAuditRepository>();
        services.AddScoped<IAdminAccountRepository, AdminAccountRepository>();
        services.AddScoped<IAdminMfaRecoveryResultRepository, AdminMfaRecoveryResultRepository>();
        services.AddHostedService<AdminMfaRecoveryResultCleanupWorker>();
        services.AddHostedService<StudentRefreshRecoveryCleanupWorker>();
        services.AddHostedService<OtpChallengeCleanupWorker>();
        services.AddSingleton<IAdminMfaRecoveryResultProtector, AdminMfaRecoveryResultProtector>();
        services.AddSingleton<IStudentRefreshTokenRecoveryProtector, StudentRefreshTokenRecoveryProtector>();
        services.AddScoped<IAdminIdentityTransaction, AdminIdentityTransaction>();
        services.AddScoped<IAdminRecoveryCodeRepository, AdminRecoveryCodeRepository>();
        services.AddScoped<IAdminSessionRepository, AdminSessionRepository>();
        services.AddScoped<IAdminAuthorizationRepository, AdminAuthorizationRepository>();
        services.AddScoped<AdminAuthorizationService>();
        services.AddSingleton(TimeProvider.System);

        if (!string.IsNullOrWhiteSpace(otpHmacKeyBase64))
        {
            byte[] otpHmacKey;
            try { otpHmacKey = Convert.FromBase64String(otpHmacKeyBase64); }
            catch (FormatException exception)
            {
                throw new InvalidOperationException("Identity:Otp:HmacKey must be valid base64.", exception);
            }
            if (otpHmacKey.Length < 32)
                throw new InvalidOperationException("Identity:Otp:HmacKey must decode to at least 32 random bytes.");
            services.AddSingleton(otpHmacKey);
            services.AddScoped<IOneTimePasswordService, SqlOneTimePasswordService>();
        }
        else
        {
            // Development/test fallback only; ProductionReadinessGuard blocks production startup.
            services.AddSingleton<IOneTimePasswordService, InMemoryOneTimePasswordService>();
        }

        services.AddScoped<ITeacherOneTimePasswordService, TeacherOneTimePasswordService>();
        services.AddSingleton<IAdminPasswordHasher, AdminPasswordHasher>();
        services.AddSingleton<IAdminTotpService, AdminTotpService>();
        services.AddSingleton<IAdminRecoveryCodeGenerator, AdminRecoveryCodeGenerator>();
        services.AddScoped<RegisterStudentAccountService>();
        services.AddScoped<VerifyStudentPhoneService>();
        services.AddScoped<ChangeStudentPhoneNumberService>();
        services.AddScoped<StudentSessionService>();
        services.AddScoped<StudentSessionAuthorizationService>();
        services.AddScoped<TeacherSessionService>();
        services.AddScoped<TeacherSignInService>();
        services.AddScoped<StudentSignInService>();
        services.AddScoped<AdminBootstrapService>();
        services.AddScoped<AdminMfaEnrollmentService>();
        services.AddScoped<AdminSessionService>();
        services.AddScoped<SuspendAdminAccountService>();
        services.AddScoped<AdminSignInService>();
        services.AddScoped<AdminMfaReplacementService>();
        return services;
    }
}
