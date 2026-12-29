using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal static class HelpStaffQueries
{
    // Recipients have no browser session. Read the same three help desk grants as
    // RecipientAccessAsync, retaining the separate live authorization on assignment.
    public static async Task<HelpStaff[]> ReadAsync(CloneDeployDbContext db, DateTimeOffset now)
    {
        var candidates = await db.Users.Where(x => x.LockoutEnd == null || x.LockoutEnd <= now)
            .OrderBy(x => x.UserName).Select(x => new { x.Id, x.UserName, x.Membership }).ToListAsync();
        var ids = candidates.Select(x => x.Id).ToArray();
        var directory = await DirectoryApplicationAccess.MappedGroupsAsync(db, ids);
        var memberships = (await db.AppUserGroupMemberships.Where(m => ids.Contains(m.AppUserId))
            .Select(m => new { m.AppUserId, m.AppUserGroupId }).ToListAsync()).ToLookup(m => m.AppUserId, m => m.AppUserGroupId);
        var administrators = (await db.AppUserGroups.Where(g => g.GrantAdministrator).Select(g => g.Id).ToListAsync()).ToHashSet();
        var views = Constants.Permissions.HelpDeskViews;
        var direct = (await db.AppUserRights.Where(r => ids.Contains(r.AppUserId) && views.Contains(r.Right))
            .Select(r => new { r.AppUserId, r.Right }).ToListAsync()).ToLookup(r => r.AppUserId, r => r.Right);
        var inherited = (await db.AppUserGroupRights.Where(r => views.Contains(r.Right))
            .Select(r => new { r.AppUserGroupId, r.Right }).ToListAsync()).ToLookup(r => r.AppUserGroupId, r => r.Right);
        var result = new List<HelpStaff>();
        foreach (var candidate in candidates)
        {
            directory.TryGetValue(candidate.Id, out var mapped);
            // A directory login with no valid mapped groups cannot use local rights.
            if (mapped is { Count: 0 }) continue;
            var groups = memberships[candidate.Id].Concat(mapped ?? []).Distinct().ToArray();
            var admin = (mapped == null && candidate.Membership == Constants.UserMembership.Admin) || groups.Any(administrators.Contains);
            var rights = direct[candidate.Id].Concat(groups.SelectMany(id => inherited[id])).ToHashSet(StringComparer.Ordinal);
            if (!admin && rights.Count == 0) continue;
            result.Add(new(candidate.Id, candidate.UserName ?? candidate.Id.ToString())
            {
                ManageAssigned = admin || rights.Contains(Constants.Permissions.HelpDeskViewAssigned),
                ManageAll = admin || rights.Contains(Constants.Permissions.HelpDeskViewAll),
                ManageUnassigned = admin || rights.Contains(Constants.Permissions.HelpDeskViewUnassigned)
            });
        }
        return result.ToArray();
    }
}
