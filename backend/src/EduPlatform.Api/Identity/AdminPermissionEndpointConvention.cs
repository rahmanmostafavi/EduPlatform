using EduPlatform.Api.Auth;
using Microsoft.AspNetCore.Builder;

namespace EduPlatform.Api.Identity;

/// <summary>Compatibility adapter that routes endpoint declarations through the validated named-policy convention.</summary>
public static class AdminPermissionEndpointConvention
{
    public static RouteHandlerBuilder RequireAdminPermission(
        this RouteHandlerBuilder builder, string permissionCode) =>
        AdminPermissionEndpointConventionExtensions.RequireAdminPermission(builder, permissionCode);
}
