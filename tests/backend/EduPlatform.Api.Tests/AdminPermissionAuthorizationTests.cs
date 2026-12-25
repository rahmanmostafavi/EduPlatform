using System.Security.Claims;
using EduPlatform.Api.Auth;
using EduPlatform.Application.Identity;
using Microsoft.AspNetCore.Authorization;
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
        var handler = new AdminPermissionAuthorizationHandler(new AdminAuthorizationService(new FakeRepository(["*"])));
        var context = new AuthorizationHandlerContext(
            [new AdminPermissionRequirement("courses.publish")], user, null);

        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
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

    private static ClaimsPrincipal CreatePrincipal(string accountType, Guid accountId) =>
        new(new ClaimsIdentity(
        [
            new Claim("account_type", accountType),
            new Claim("sub", accountId.ToString())
        ], "test"));

    private sealed class FakeRepository(IReadOnlyList<string> permissions) : IAdminAuthorizationRepository
    {
        public Task AssignInitialSuperAdminAsync(Guid adminAccountId, DateTimeOffset assignedAt, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(Guid adminAccountId, CancellationToken cancellationToken) =>
            Task.FromResult(permissions);
    }
}
