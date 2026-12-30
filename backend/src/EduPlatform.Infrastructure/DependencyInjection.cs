using EduPlatform.Application.Identity;
using EduPlatform.Application.Content;
using EduPlatform.Application.Commerce;
using EduPlatform.Infrastructure.Identity;
using EduPlatform.Infrastructure.Persistence;
using EduPlatform.Infrastructure.Commerce;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EduPlatform.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddEduPlatformInfrastructure(
        this IServiceCollection services,
        string sqlServerConnectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sqlServerConnectionString);

        services.AddDbContext<EduPlatformDbContext>(options =>
            options.UseSqlServer(sqlServerConnectionString));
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
        services.AddSingleton<IAdminMfaRecoveryResultProtector, AdminMfaRecoveryResultProtector>();
        services.AddSingleton<IStudentRefreshTokenRecoveryProtector, StudentRefreshTokenRecoveryProtector>();
        services.AddScoped<IAdminIdentityTransaction, AdminIdentityTransaction>();
        services.AddScoped<IAdminRecoveryCodeRepository, AdminRecoveryCodeRepository>();
        services.AddScoped<IAdminSessionRepository, AdminSessionRepository>();
        services.AddScoped<IAdminAuthorizationRepository, AdminAuthorizationRepository>();
        services.AddScoped<AdminAuthorizationService>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IOneTimePasswordService, InMemoryOneTimePasswordService>();
        services.AddSingleton<ITeacherOneTimePasswordService>(provider =>
            new TeacherOneTimePasswordService(new InMemoryOneTimePasswordService(
                provider.GetRequiredService<IOneTimePasswordDelivery>(),
                provider.GetRequiredService<TimeProvider>())));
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
