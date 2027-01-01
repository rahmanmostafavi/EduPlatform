using EduPlatform.Api.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.Options;
using Xunit;

namespace EduPlatform.Api.Tests;

public sealed class AdminPermissionPolicyProviderTests
{
    private readonly AdminPermissionPolicyProvider _provider =
        new(Options.Create(new AuthorizationOptions()));

    [Theory]
    [InlineData("courses.publish")]
    [InlineData("admin.commerce.manage")]
    [InlineData("teachers:approve")]
    [InlineData("reports_export")]
    public async Task BuildsAuthenticatedPermissionPolicy(string permissionCode)
    {
        var policy = await _provider.GetPolicyAsync(AdminPermissionPolicyProvider.PolicyPrefix + permissionCode);

        Assert.NotNull(policy);
        Assert.Contains(policy!.Requirements, requirement =>
            requirement is AdminPermissionRequirement permission &&
            permission.PermissionCode == permissionCode);
        Assert.Contains(policy.Requirements, requirement => requirement is DenyAnonymousAuthorizationRequirement);
        Assert.Equal(JwtBearerDefaults.AuthenticationScheme, Assert.Single(policy.AuthenticationSchemes));
    }

    [Theory]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("Courses.Publish")]
    [InlineData("courses..publish")]
    [InlineData("courses/publish")]
    [InlineData(".courses")]
    [InlineData("courses.")]
    [InlineData("courses permission")]
    [InlineData(" courses")]
    public async Task RejectsInvalidPermissionPolicyNames(string permissionCode)
    {
        var policy = await _provider.GetPolicyAsync(AdminPermissionPolicyProvider.PolicyPrefix + permissionCode);

        Assert.Null(policy);
    }

    [Fact]
    public async Task RejectsPermissionCodeLongerThanOneHundredCharacters()
    {
        var permissionCode = "a" + new string('b', 100);

        var policy = await _provider.GetPolicyAsync(
            AdminPermissionPolicyProvider.PolicyPrefix + permissionCode);

        Assert.Null(policy);
    }

    [Fact]
    public async Task UnknownNonPermissionPolicyFallsBackToDefaultProvider()
    {
        var policy = await _provider.GetPolicyAsync("not-an-admin-permission-policy");

        Assert.Null(policy);
    }
}
