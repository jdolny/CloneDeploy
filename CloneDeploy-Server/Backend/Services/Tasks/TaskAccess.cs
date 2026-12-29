using System.Security.Claims;
using CloneDeploy_Server.Backend.Auth;
using CloneDeploy_Server.Backend.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;

namespace CloneDeploy_Server.Backend.Services;

public sealed record TaskAccess(ClaimsPrincipal User, int UserId, bool ViewAll, bool ManageAll)
{
    public bool CanView(int? owner) => ViewAll || owner == UserId;
    public bool CanManage(int? owner) => ManageAll || owner == UserId;

    public static async Task<TaskAccess?> ReadAsync(AuthenticationStateProvider authentication, IAuthorizationService authorization)
    {
        var user = (await authentication.GetAuthenticationStateAsync()).User;
        return await ReadAsync(new PermissionEvaluation(user, authorization));
    }

    internal static async Task<TaskAccess?> ReadAsync(PermissionEvaluation evaluation)
    {
        var user = evaluation.User;
        if (user.Identity?.IsAuthenticated != true || !int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) || id <= 0)
            return null;
        if (!await evaluation.AllowsAsync(Constants.Permissions.TaskOwnAccess)) return null;
        var manage = await evaluation.AllowsAsync(Constants.Permissions.TaskManageAll);
        var view = manage || await evaluation.AllowsAsync(Constants.Permissions.TaskViewAll);
        return new(user, id, view, manage);
    }
}
