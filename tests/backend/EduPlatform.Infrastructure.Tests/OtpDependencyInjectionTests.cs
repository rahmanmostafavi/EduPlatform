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

    [Fact]
    public async Task MissingDeliveryProviderFailsClosedInsteadOfFailingDependencyResolution()
    {
        var services = new ServiceCollection();
        services.AddEduPlatformInfrastructure(
            "Server=localhost;Database=EduPlatformTests;Trusted_Connection=True;TrustServerCertificate=True");
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var otp = scope.ServiceProvider.GetRequiredService<IOneTimePasswordService>();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => otp.RequestCodeAsync(PhoneNumber, CancellationToken.None));
        Assert.Contains("No OTP delivery provider", exception.Message);
    }

    [Fact]
    public void SqlOtpImplementationIsSelectedOnlyWhenDedicatedHmacKeyIsConfigured()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IOneTimePasswordDelivery>(new FakeDelivery());
        var key = Convert.ToBase64String(Enumerable.Range(1, 32).Select(value => (byte)value).ToArray());
        services.AddEduPlatformInfrastructure(
            "Server=localhost;Database=EduPlatformTests;Trusted_Connection=True;TrustServerCertificate=True",
            key);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<EduPlatform.Infrastructure.Identity.SqlOneTimePasswordService>(
            scope.ServiceProvider.GetRequiredService<IOneTimePasswordService>());
    }

    [Fact]
    public void InvalidDedicatedHmacKeyFailsDependencyRegistration()
    {
        var services = new ServiceCollection();
        Assert.Throws<InvalidOperationException>(() => services.AddEduPlatformInfrastructure(
            "Server=localhost;Database=EduPlatformTests;Trusted_Connection=True;TrustServerCertificate=True",
            Convert.ToBase64String(new byte[] { 1, 2, 3 })));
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
