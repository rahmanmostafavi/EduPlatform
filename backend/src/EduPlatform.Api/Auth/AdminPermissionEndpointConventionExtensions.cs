using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace EduPlatform.Api.Auth;

public static class AdminPermissionEndpointConventionExtensions
{
    /// <summary>Requires an active administrator account with the specified database-backed permission.</summary>
    public static TBuilder RequireAdminPermission<TBuilder>(this TBuilder builder, string permissionCode)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionCode);
        var normalized = permissionCode.Trim().ToLowerInvariant();
        if (!AdminPermissionPolicyProvider.IsValidPermissionCode(normalized) || normalized == "*")
            throw new ArgumentException("A concrete, valid administrator permission code is required.", nameof(permissionCode));

        return (TBuilder)builder.RequireAuthorization(AdminPermissionPolicyProvider.PolicyPrefix + normalized);
    }
}
