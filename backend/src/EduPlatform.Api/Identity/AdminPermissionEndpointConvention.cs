using EduPlatform.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;

namespace EduPlatform.Api.Identity;

public static class AdminPermissionEndpointConvention
{
    public static RouteHandlerBuilder RequireAdminPermission(
        this RouteHandlerBuilder builder, string permissionCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionCode);
        return builder.RequireAuthorization(policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.AddRequirements(new AdminPermissionRequirement(permissionCode.Trim().ToLowerInvariant()));
        });
    }
}
