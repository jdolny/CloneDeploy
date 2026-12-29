using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using CloneDeploy_Server.Backend.Services;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Data;

internal sealed record DeviceScope(bool IncludeAll, bool ExcludeAll, int[] IncludedGroups, int[] ExcludedGroups,
    long BeforeTransaction, string Reason)
{
    internal static DeviceScope Denied(string reason) => new(false, false, [], [], 0, reason);

    internal static async Task<DeviceScope?> ResolveAsync(CloneDeployDbContext db, int userId, CancellationToken ct = default)
    {
        if (!await db.Set<DeviceAccessRule>().AnyAsync(ct)) return null;
        var access = await DirectoryApplicationAccess.ForUserAsync(db, userId, ct);
        if (!access.Allowed) return Denied("Application access denied.");
        if (access.Administrator) return null;
        var rules = await db.Set<DeviceAccessRule>().AsNoTracking().Where(x => x.AppUserId == userId ||
            (x.AppUserGroupId.HasValue && access.GroupIds.Contains(x.AppUserGroupId.Value))).ToListAsync(ct);
        return await CombineAsync(db, rules, ct);
    }

    internal static async Task<DeviceScope?> CombineAsync(CloneDeployDbContext db, List<DeviceAccessRule> rules, CancellationToken ct)
    {
        if (rules.Count == 0) return null;
        var included = rules.SelectMany(x => x.IncludedGroups).ToHashSet();
        var excluded = rules.SelectMany(x => x.ExcludedGroups).ToHashSet();
        included.ExceptWith(excluded);
        if (included.Count == 0) return Denied("No included groups remain after exclusions.");

        var ids = included.Union(excluded).ToArray();
        var groups = await db.DeviceGroups.Where(x => ids.Contains(x.Id))
            .Select(x => new { x.Id, x.Type, x.MembershipEvaluatedAtUtc, x.AccessSnapshot }).ToListAsync(ct);
        if (groups.Count != ids.Length) return Denied("A referenced device group is unavailable.");

        // The built-in group has live membership and no stored membership rows.
        var includeAll = false;
        var excludeAll = false;
        long before = long.MaxValue;
        foreach (var group in groups)
        {
            if (group.Type == DeviceGroupType.AllDevices)
            {
                includeAll = included.Remove(group.Id);
                excludeAll = excluded.Remove(group.Id);
            }
            else if (group.Type == DeviceGroupType.Dynamic)
            {
                if (excluded.Contains(group.Id))
                {
                    if (group.MembershipEvaluatedAtUtc == null || group.AccessSnapshot == 0)
                        return Denied("Waiting for an excluded dynamic group to sync.");
                    before = Math.Min(before, group.AccessSnapshot);
                }
                if (group.MembershipEvaluatedAtUtc == null) included.Remove(group.Id);
            }
        }
        return new(includeAll, excludeAll, included.ToArray(), excluded.ToArray(), before,
            "Matching devices after all group exclusions.");
    }
}
