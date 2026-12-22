using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal static class MonitoringScopes
{
    internal static int Count(IMonitoringScope scope) => scope.DeviceIds.Length + scope.GroupIds.Length +
        scope.NetworkDeviceIds.Length + scope.ServiceIds.Length + scope.ProfileIds.Length;

    internal static bool Valid(IMonitoringScope scope) => System.Enum.IsDefined(scope.Scope) &&
        (scope.Scope == MonitoringScope.Selected ? Count(scope) > 0 : Count(scope) == 0);

    internal static async Task<bool> TargetsExistAsync(CloneDeployDbContext db, IMonitoringScope scope)
    {
        var profiles = scope.ProfileIds;
        var devices = scope.DeviceIds;
        var groups = scope.GroupIds;
        var network = scope.NetworkDeviceIds;
        var services = scope.ServiceIds;
        return (profiles.Length == 0 || await db.Set<MonitoringProfile>().CountAsync(p => p.DirectCheckId == null && profiles.Contains(p.Id)) == profiles.Length)
            && (devices.Length == 0 || await DeviceGroupMembershipQuery.AllDevices(db).CountAsync(d => devices.Contains(d.Id)) == devices.Length)
            && (groups.Length == 0 || await db.DeviceGroups.CountAsync(g => groups.Contains(g.Id)) == groups.Length)
            && (network.Length == 0 || await db.Set<NetworkTarget>().CountAsync(t => !t.IsService && network.Contains(t.Id)) == network.Length)
            && (services.Length == 0 || await db.Set<NetworkTarget>().CountAsync(t => t.IsService && services.Contains(t.Id)) == services.Length);
    }

    // Union active windows in SQL, without expanding a whole fleet into application memory.
    internal static IQueryable<int> MaintainedResources(CloneDeployDbContext db, MonitorMaintenance[] windows)
    {
        var all = windows.Any(w => w.Scope == MonitoringScope.All);
        var managed = all || windows.Any(w => w.Scope == MonitoringScope.ManagedDevices);
        var network = all || windows.Any(w => w.Scope == MonitoringScope.NetworkDevices);
        var services = all || windows.Any(w => w.Scope == MonitoringScope.Services);
        var devices = windows.SelectMany(w => w.DeviceIds).Distinct().ToArray();
        var groups = windows.SelectMany(w => w.GroupIds).Distinct().ToArray();
        var targets = windows.SelectMany(w => w.NetworkDeviceIds.Concat(w.ServiceIds)).Distinct().ToArray();
        var members = DeviceGroupMembershipQuery.DeviceIds(db, groups);
        return DeviceGroupMembershipQuery.AllDevices(db)
            .Where(d => managed || devices.Contains(d.Id) || groups.Length > 0 && members.Contains(d.Id))
            .Select(d => d.Id)
            .Concat(db.Set<NetworkTarget>().Where(t => targets.Contains(t.Id) || (t.IsService ? services : network)).Select(t => -t.Id));
    }

    // Resolve one batch of subjects for both queuing and delivery. Probe health belongs to the agent.
    internal static async Task<Subjects> SubjectsAsync(CloneDeployDbContext db, int[] ids, CancellationToken ct)
    {
        var network = ids.Where(id => id < 0).Select(id => -id).ToArray();
        var devices = ids.Where(id => id > 0).ToArray();
        var services = network.Length == 0 ? [] : await db.Set<NetworkTarget>()
            .Where(t => t.IsService && network.Contains(t.Id)).Select(t => t.Id).ToHashSetAsync(ct);
        var memberships = new Dictionary<int, HashSet<int>>();
        if (devices.Length > 0)
        {
            var all = await db.DeviceGroups.Where(g => g.Type == DeviceGroupType.AllDevices).Select(g => g.Id).ToArrayAsync(ct);
            foreach (var id in devices) memberships[id] = [.. all];
            foreach (var m in await db.DeviceGroupMemberships.Where(m => devices.Contains(m.DeviceId))
                .Select(m => new { m.DeviceId, m.DeviceGroupId }).ToListAsync(ct))
                memberships[m.DeviceId].Add(m.DeviceGroupId);
        }
        return new Subjects(services, memberships);
    }

    internal sealed record Subjects(HashSet<int> Services, Dictionary<int, HashSet<int>> Memberships)
    {
        internal bool Matches(MonitorNotificationRule rule, int id) => rule.Scope switch
        {
            MonitoringScope.All => true,
            MonitoringScope.ManagedDevices => id > 0,
            MonitoringScope.NetworkDevices => id < 0 && !Services.Contains(-id),
            MonitoringScope.Services => id < 0 && Services.Contains(-id),
            MonitoringScope.Selected when id > 0 => rule.DeviceIds.Contains(id) ||
                Memberships.TryGetValue(id, out var groups) && groups.Overlaps(rule.GroupIds),
            MonitoringScope.Selected => (Services.Contains(-id) ? rule.ServiceIds : rule.NetworkDeviceIds).Contains(-id),
            _ => false
        };
    }
}
