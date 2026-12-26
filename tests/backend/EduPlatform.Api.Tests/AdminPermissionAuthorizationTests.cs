using System.Security.Claims;
using EduPlatform.Api.Auth;
using EduPlatform.Application.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace EduPlatform.Api.Tests;

public sealed class AdminPermissionAuthorizationTests
{
    [Fact]
    public async Task AdminWithPermissionSatisfiesRequirement()
    {
        var adminId = Guid.NewGuid();
        var user = CreatePrincipal("admin", adminId);
        var handler = new AdminPermissionAuthorizationHandler(new AdminAuthorizationService(new FakeRepository(["courses.publish"])));
        var context = new AuthorizationHandlerContext(
            [new AdminPermissionRequirement("courses.publish")], user, null);

        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task StudentTokenCannotSatisfyAdministratorPermission()
    {
        var studentId = Guid.NewGuid();
        var user = CreatePrincipal("student", studentId);
        var repository = new RecordingRepository(["*"]);
        var handler = new AdminPermissionAuthorizationHandler(new AdminAuthorizationService(repository));
        var context = new AuthorizationHandlerContext(
            [new AdminPermissionRequirement("courses.publish")], user, null);

        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
        Assert.Equal(0, repository.Calls);
    }

    [Fact]
    public async Task RevokedAdministratorSessionCannotUseStillValidAccessToken()
    {
        var repository = new RecordingRepository(["*"]) { SessionActive = false };
        var handler = new AdminPermissionAuthorizationHandler(new AdminAuthorizationService(repository));
        var context = new AuthorizationHandlerContext(
            [new AdminPermissionRequirement("courses.publish")],
            CreatePrincipal("admin", Guid.NewGuid()), null);

        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
        Assert.Equal(0, repository.Calls);
        Assert.Equal(0, repository.SessionChecks);
        Assert.Equal(1, repository.CombinedChecks);
    }

    [Fact]
    public async Task AdminTokenWithoutSessionClaimIsDenied()
    {
        var repository = new RecordingRepository(["*"]);
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("account_type", "admin"),
            new Claim("sub", Guid.NewGuid().ToString())
        ], "test"));
        var handler = new AdminPermissionAuthorizationHandler(new AdminAuthorizationService(repository));
        var context = new AuthorizationHandlerContext(
            [new AdminPermissionRequirement("courses.publish")], user, null);

        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
        Assert.Equal(0, repository.SessionChecks);
        Assert.Equal(0, repository.Calls);
    }

    [Fact]
    public async Task AdminWithoutPermissionIsDenied()
    {
        var user = CreatePrincipal("admin", Guid.NewGuid());
        var handler = new AdminPermissionAuthorizationHandler(new AdminAuthorizationService(new FakeRepository(["courses.read"])));
        var context = new AuthorizationHandlerContext(
            [new AdminPermissionRequirement("courses.publish")], user, null);

        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    [InlineData("")]
    public async Task AdminWithMissingOrMalformedSubjectIsDenied(string? subject)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        new[] { new Claim("account_type", "admin") }
            .Concat(subject is null ? Enumerable.Empty<Claim>() : new[] { new Claim("sub", subject) }), "test"));
        var repository = new RecordingRepository(["*"]);
        var handler = new AdminPermissionAuthorizationHandler(new AdminAuthorizationService(repository));
        var context = new AuthorizationHandlerContext(
            [new AdminPermissionRequirement("courses.publish")], user, null);

        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
        Assert.Equal(0, repository.Calls);
    }

    [Fact]
    public async Task RequestCancellationTokenIsPassedToPermissionLookup()
    {
        using var cancellation = new CancellationTokenSource();
        var httpContext = new DefaultHttpContext();
        httpContext.RequestAborted = cancellation.Token;
        var repository = new RecordingRepository(["courses.publish"]);
        var handler = new AdminPermissionAuthorizationHandler(new AdminAuthorizationService(repository));
        var context = new AuthorizationHandlerContext(
            [new AdminPermissionRequirement("courses.publish")],
            CreatePrincipal("admin", Guid.NewGuid()), httpContext);

        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
        Assert.Equal(cancellation.Token, repository.LastCancellationToken);
    }

    [Fact]
    public async Task NonHttpAuthorizationResourceUsesNonCancelableToken()
    {
        var repository = new RecordingRepository(["courses.publish"]);
        var handler = new AdminPermissionAuthorizationHandler(new AdminAuthorizationService(repository));
        var context = new AuthorizationHandlerContext(
            [new AdminPermissionRequirement("courses.publish")],
            CreatePrincipal("admin", Guid.NewGuid()), new object());

        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
        Assert.Equal(CancellationToken.None, repository.LastCancellationToken);
    }

    private static ClaimsPrincipal CreatePrincipal(string accountType, Guid accountId) =>
        new(new ClaimsIdentity(
        [
            new Claim("account_type", accountType),
            new Claim("sub", accountId.ToString()),
            new Claim("sid", Guid.NewGuid().ToString())
        ], "test"));

    private sealed class FakeRepository(IReadOnlyList<string> permissions) : IAdminAuthorizationRepository
    {
        public Task<bool> AssignInitialSuperAdminAsync(Guid adminAccountId, DateTimeOffset assignedAt, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(Guid adminAccountId, CancellationToken cancellationToken) =>
            Task.FromResult(permissions);

        public Task<bool> IsSessionActiveAsync(Guid adminAccountId, Guid sessionId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken) =>
            Task.FromResult(adminAccountId != Guid.Empty && sessionId != Guid.Empty);
    }

    private sealed class RecordingRepository(IReadOnlyList<string> permissions) : IAdminAuthorizationRepository
    {
        public int Calls { get; private set; }
        public int SessionChecks { get; private set; }
        public int CombinedChecks { get; private set; }
        public bool SessionActive { get; init; } = true;
        public CancellationToken LastCancellationToken { get; private set; }

        public Task<bool> AssignInitialSuperAdminAsync(Guid adminAccountId, DateTimeOffset assignedAt, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(Guid adminAccountId, CancellationToken cancellationToken)
        {
            Calls++;
            LastCancellationToken = cancellationToken;
            return Task.FromResult(permissions);
        }

        public Task<bool> IsSessionActiveAsync(Guid adminAccountId, Guid sessionId, DateTimeOffset now, TimeSpan inactivityLimit, CancellationToken cancellationToken)
        {
            SessionChecks++;
            LastCancellationToken = cancellationToken;
            return Task.FromResult(SessionActive);
        }

        public Task<bool> HasPermissionForActiveSessionAsync(
            Guid adminAccountId, Guid sessionId, string permissionCode, DateTimeOffset now,
            TimeSpan inactivityLimit, CancellationToken cancellationToken)
        {
            CombinedChecks++;
            LastCancellationToken = cancellationToken;
            return Task.FromResult(SessionActive &&
                (permissions.Contains("*", StringComparer.Ordinal) ||
                 permissions.Contains(permissionCode, StringComparer.Ordinal)));
        }
    }
}
