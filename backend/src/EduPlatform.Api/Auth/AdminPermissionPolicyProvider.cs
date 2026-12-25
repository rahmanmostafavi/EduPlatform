using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace EduPlatform.Api.Auth;

/// <summary>Resolves database-backed administrator permission policies by stable permission code.</summary>
public sealed class AdminPermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    : DefaultAuthorizationPolicyProvider(options)
{
    public const string PolicyPrefix = "AdminPermission:";

    public override Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!policyName.StartsWith(PolicyPrefix, StringComparison.Ordinal))
            return base.GetPolicyAsync(policyName);

        var permissionCode = policyName[PolicyPrefix.Length..];
        if (!IsValidPermissionCode(permissionCode))
            return Task.FromResult<AuthorizationPolicy?>(null);

        var policy = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .AddRequirements(new AdminPermissionRequirement(permissionCode))
            .Build();

        return Task.FromResult<AuthorizationPolicy?>(policy);
    }

    private static bool IsValidPermissionCode(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 100 || value == "*")
            return false;

        var segments = value.Split(['.', ':', '_', '-'], StringSplitOptions.None);
        return segments.Length > 0 && segments.All(segment =>
            segment.Length > 0 &&
            segment.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9'));
    }
}
