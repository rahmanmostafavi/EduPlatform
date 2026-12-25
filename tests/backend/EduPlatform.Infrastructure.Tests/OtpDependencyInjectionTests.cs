using EduPlatform.Application.Identity;
using EduPlatform.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EduPlatform.Infrastructure.Tests;

public sealed class OtpDependencyInjectionTests
{
    private const string PhoneNumber = "+989123456789";

    [Fact]
    public async Task StudentAndTeacherOtpStateSurvivesAcrossRequestScopesWithoutSharingCodes()
    {
        var delivery = new FakeDelivery();
        var services = new ServiceCollection();
        services.AddSingleton<IOneTimePasswordDelivery>(delivery);
        services.AddEduPlatformInfrastructure(
            "Server=localhost;Database=EduPlatformTests;Trusted_Connection=True;TrustServerCertificate=True");

        using var provider = services.BuildServiceProvider();

        using (var requestScope = provider.CreateScope())
        {
            await requestScope.ServiceProvider
                .GetRequiredService<IOneTimePasswordService>()
                .RequestCodeAsync(PhoneNumber, CancellationToken.None);
        }

        var studentCode = delivery.LastCode;
        Assert.NotNull(studentCode);

        using (var requestScope = provider.CreateScope())
        {
            var teacherOtp = requestScope.ServiceProvider.GetRequiredService<ITeacherOneTimePasswordService>();
            Assert.False(await teacherOtp.VerifyCodeAsync(PhoneNumber, studentCode, CancellationToken.None));
        }

        using (var requestScope = provider.CreateScope())
        {
            var studentOtp = requestScope.ServiceProvider.GetRequiredService<IOneTimePasswordService>();
            Assert.True(await studentOtp.VerifyCodeAsync(PhoneNumber, studentCode, CancellationToken.None));
        }

        using (var requestScope = provider.CreateScope())
        {
            await requestScope.ServiceProvider
                .GetRequiredService<ITeacherOneTimePasswordService>()
                .RequestCodeAsync(PhoneNumber, CancellationToken.None);
        }

        var teacherCode = delivery.LastCode;
        Assert.NotNull(teacherCode);

        using (var requestScope = provider.CreateScope())
        {
            var teacherOtp = requestScope.ServiceProvider.GetRequiredService<ITeacherOneTimePasswordService>();
            Assert.True(await teacherOtp.VerifyCodeAsync(PhoneNumber, teacherCode, CancellationToken.None));
        }
    }

    private sealed class FakeDelivery : IOneTimePasswordDelivery
    {
        public string? LastCode { get; private set; }

        public Task SendAsync(string phoneNumberE164, string code, CancellationToken cancellationToken)
        {
            LastCode = code;
            return Task.CompletedTask;
        }
    }
}
