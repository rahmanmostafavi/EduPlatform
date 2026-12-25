using System.Security.Claims;
using EduPlatform.Application.Identity;
using Microsoft.AspNetCore.Authorization;

namespace EduPlatform.Api.Auth;

public sealed record AdminPermissionRequirement(string PermissionCode) : IAuthorizationRequirement;

public sealed class AdminPermissionAuthorizationHandler(AdminAuthorizationService authorizationService)
    : AuthorizationHandler<AdminPermissionRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, AdminPermissionRequirement requirement)
    {
        if (!string.Equals(context.User.FindFirstValue("account_type"), "admin", StringComparison.Ordinal))
            return;

        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier) ??
                           context.User.FindFirstValue("sub"), out var adminAccountId))
            return;

        if (await authorizationService.HasPermissionAsync(adminAccountId, requirement.PermissionCode, CancellationToken.None))
            context.Succeed(requirement);
    }
}
