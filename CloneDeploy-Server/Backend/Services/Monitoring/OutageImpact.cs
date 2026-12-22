using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed partial class MonitoringAdministration
{
    private async Task AddImpactAsync(CloneDeployDbContext db, List<MonitorIncident> alerts, bool details = false,
        List<NetworkDependency>? links = null, HashSet<int>? blocked = null, CancellationToken ct = default)
    {
        var candidates = alerts.Where(a => a.DeviceId < 0 && a.MonitorId > 0 && a.ClosedUtc == null && !a.Retired).ToArray();
        if (candidates.Length == 0) return;
        links ??= await db.Set<NetworkDependency>().AsNoTracking().ToListAsync(ct);
        if (links.Count == 0) return;
        blocked ??= (await NetworkDependencies.ReadAsync(db, DateTime.UtcNow, ct, links)).Blocked;
        if (blocked.Count == 0) return;
        var canView = await access.AllowedAsync(Constants.Permissions.DeviceView);
        var children = links.Where(l => l.TargetId != null || canView)
            .Where(l => blocked.Contains(l.DeviceId ?? -l.TargetId!.Value)).ToLookup(l => -l.ParentId);
        var impacted = new Dictionary<MonitorIncident, HashSet<int>>();
        var all = new HashSet<int>();
        foreach (var alert in candidates)
        {
            // A blocked parent is itself downstream. Attribute the outage to the failed upstream checks.
            if (blocked.Contains(alert.DeviceId)) continue;
            var seen = new HashSet<int>();
            var pending = new Stack<int>();
            pending.Push(alert.DeviceId);
            while (pending.TryPop(out var parent))
            {
                foreach (var link in children[parent])
                {
                    if (parent == alert.DeviceId && link.MonitorId != alert.MonitorId) continue;
                    int child = link.DeviceId ?? -link.TargetId!.Value;
                    if (seen.Add(child) && child < 0) pending.Push(child);
                }
            }
            if (seen.Count == 0) continue;
            impacted.Add(alert, seen);
            all.UnionWith(seen);
        }
        if (all.Count == 0) return;
        var networkIds = all.Where(x => x < 0).Select(x => -x).ToArray();
        var names = await db.Set<NetworkTarget>().Where(n => n.Enabled && networkIds.Contains(n.Id))
            .ToDictionaryAsync(n => -n.Id, n => n.Name, ct);
        var deviceIds = all.Where(x => x > 0).ToArray();
        if (deviceIds.Length > 0)
            foreach (var device in await DeviceGroupMembershipQuery.AllDevices(db).Where(d => deviceIds.Contains(d.Id))
                .Select(d => new { d.Id, d.Name }).ToListAsync(ct))
                names[device.Id] = device.Name;
        var ids = names.Keys.ToArray();
        var open = await db.Set<MonitorIncident>().Where(a => ids.Contains(a.DeviceId) && a.ClosedUtc == null && !a.Retired)
            .GroupBy(a => a.DeviceId).Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        foreach (var (alert, subjects) in impacted)
        {
            subjects.RemoveWhere(id => !names.ContainsKey(id));
            if (subjects.Count == 0) continue;
            alert.Impact = new(subjects.Count, subjects.Sum(id => open.GetValueOrDefault(id)),
                details ? subjects.Select(id => new AffectedSubject(id, names[id], open.GetValueOrDefault(id)))
                    .OrderByDescending(s => s.OpenAlerts).ThenBy(s => s.Name).ToList() : []);
        }
    }
}
