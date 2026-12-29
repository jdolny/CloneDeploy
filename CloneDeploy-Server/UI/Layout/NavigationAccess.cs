using System.Security.Claims;
using CloneDeploy_Server.Backend.Auth;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Services;
using Microsoft.AspNetCore.Authorization;

namespace CloneDeploy_Server.UI.Layout;

// Menu visibility only. Routes and operations still authorize independently.
internal sealed class NavigationAccess(bool administrator, IReadOnlySet<string> grants)
{
    public bool Allows(string policy) => administrator ||
        policy != Constants.Permissions.AdminOnly && PermissionHandler.Matches(policy, grants);

    public static async Task<NavigationAccess?> LoadAsync(ClaimsPrincipal user, IAuthorizationService authorization,
        AppUserPermissionService permissions)
    {
        if (user.Identity?.IsAuthenticated != true ||
            !int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ||
            !(await authorization.AuthorizeAsync(user, null, new MfaEnrollmentRequirement())).Succeeded)
            return null;

        var access = await permissions.GetDirectoryAccessAsync(userId);
        if (!access.Allowed) return null;
        if (access.Administrator) return new(true, new HashSet<string>());

        var effective = await permissions.GetEffectivePermissionsAsync(userId, access);
        return effective.HasData ? new(false, effective.Data.Selected) : null;
    }
}
