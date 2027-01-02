using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace EduPlatform.Api.Auth;

/// <summary>Resolves database-backed administrator permission policies by stable permission code.</summary>
public sealed class AdminPermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    : DefaultAuthorizationPolicyProvider(options)
{
    public const string PolicyPrefix = "AdminPermission:";
    private static readonly Regex PermissionCodePattern = new(
        "^[a-z][a-z0-9]*(?:[.:_-][a-z0-9]+)*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool IsValidPermissionCode(string? permissionCode) =>
        !string.IsNullOrWhiteSpace(permissionCode) &&
        permissionCode.Length <= 100 &&
        PermissionCodePattern.IsMatch(permissionCode);

    public override Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!policyName.StartsWith(PolicyPrefix, StringComparison.Ordinal))
            return base.GetPolicyAsync(policyName);

        var permissionCode = policyName[PolicyPrefix.Length..];
        if (!IsValidPermissionCode(permissionCode) || permissionCode == "*")
            return Task.FromResult<AuthorizationPolicy?>(null);

        var policy = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .AddRequirements(new AdminPermissionRequirement(permissionCode))
            .Build();

        return Task.FromResult<AuthorizationPolicy?>(policy);
    }
}
