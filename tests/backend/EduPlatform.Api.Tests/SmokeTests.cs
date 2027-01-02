using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace EduPlatform.Api.Tests;

public sealed class SmokeTests : IDisposable
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public SmokeTests()
    {
        _factory = new WebApplicationFactory<Program>();
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task VersionedHealthEndpointReturnsHealthyPayload()
    {
        var response = await _client.GetAsync("/api/v1/health");

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Health endpoint returned {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        using var payload = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var root = payload.RootElement;
        Assert.Equal("healthy", root.GetProperty("status").GetString());
        Assert.Equal("EduPlatform.Api", root.GetProperty("service").GetString());
        Assert.Equal("0.1.0", root.GetProperty("version").GetString());
    }

    [Fact]
    public async Task FrameworkHealthEndpointReturnsSuccess()
    {
        var response = await _client.GetAsync("/health");

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Framework health endpoint returned {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    [Fact]
    public async Task CourseCatalogFailsClosedWhenPersistenceIsNotConfigured()
    {
        var response = await _client.GetAsync("/api/v1/catalog/courses");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task SignInRequestFailsClosedWhenIdentityIsNotConfigured()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/identity/sign-in/request-code",
            new { phoneNumberE164 = "+989123456789" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task SignInVerificationFailsClosedWhenIdentityIsNotConfigured()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/identity/sign-in/verify-code",
            new { phoneNumberE164 = "+989123456789", code = "123456", deviceLabel = "Android" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task SessionLogoutFailsClosedWhenIdentityIsNotConfigured()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/identity/session/logout",
            new { refreshToken = "opaque-refresh-token" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task RegistrationEndpointFailsClosedWhenIdentityIsNotConfigured()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/identity/register",
            new { phoneNumberE164 = "+989123456789" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task PhoneVerificationEndpointFailsClosedWhenIdentityIsNotConfigured()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/identity/verify-phone",
            new { phoneNumberE164 = "+989123456789", code = "123456" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task PaymentStartRequiresStudentAuthentication()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/payments/attempts",
            new { purchaseId = Guid.NewGuid(), providerCode = "not-configured", idempotencyKey = "test-key" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AdminCourseOfferUpdateRequiresAdministratorAuthentication()
    {
        var response = await _client.PutAsJsonAsync(
            $"/api/v1/admin/courses/{Guid.NewGuid()}/offer",
            new
            {
                listPriceToman = 100_000,
                discountToman = 10_000,
                teacherRevenueShareBasisPoints = 8_000,
                isAvailable = true
            });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CoursePurchaseRequiresStudentAuthentication()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/purchases",
            new { courseId = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task StudentPurchaseHistoryRequiresStudentAuthentication()
    {
        var response = await _client.GetAsync("/api/v1/purchases");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task StudentPurchaseDetailsRequireStudentAuthentication()
    {
        var response = await _client.GetAsync($"/api/v1/purchases/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task PaymentCallbackFailsClosedWhenProviderAndPersistenceAreNotConfigured()
    {
        var response = await _client.PostAsJsonAsync(
            $"/api/v1/payments/attempts/{Guid.NewGuid()}/confirm",
            new { callbackData = new Dictionary<string, string> { ["status"] = "success" } });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task AdministratorIdentityEndpointsFailClosedWhenIdentityAndSigningAreNotConfigured()
    {
        var signIn = await _client.PostAsJsonAsync(
            "/api/v1/admin-auth/sign-in",
            new { username = "admin", password = "invalid", totpCode = "000000", deviceLabel = "test" });
        var recoverySignIn = await _client.PostAsJsonAsync(
            "/api/v1/admin-auth/sign-in/recovery",
            new { username = "admin", password = "invalid", recoveryCode = "invalid", deviceLabel = "test" });
        var refresh = await _client.PostAsJsonAsync(
            "/api/v1/admin-auth/session/refresh",
            new { refreshToken = "invalid" });
        var logout = await _client.PostAsJsonAsync(
            "/api/v1/admin-auth/session/logout",
            new { refreshToken = "invalid" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, signIn.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, recoverySignIn.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, refresh.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, logout.StatusCode);
    }
}
