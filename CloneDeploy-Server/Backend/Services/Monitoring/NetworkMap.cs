using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

// Same signed subject identifiers as NetworkDependencies.
public sealed record MapNode(int Id, string Name, string Address, NetworkDeviceType? Kind, string Status);
public sealed record MapLink(int Parent, int Child, string Monitor, string Status);
public sealed record NetworkMap(List<MapNode> Nodes, List<MapLink> Links, bool CanViewDevices, DateTime AsOfUtc);

public sealed partial class MonitoringAdministration
{
    private static string TargetHealth(bool enabled, bool blocked, IEnumerable<bool?> checks)
    {
        if (!enabled) return "Disabled";
        if (blocked) return "Unreachable";
        var any = false;
        var unknown = false;
        foreach (var check in checks)
        {
            any = true;
            if (check == false) return "Failed";
            unknown |= check == null;
        }
        return any && !unknown ? "Healthy" : "Unknown";
    }

    public Task<ServiceResult<NetworkMap>> NetworkMapAsync(bool includeDevices) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<NetworkMap>.Fail(Forbidden);
        var canView = await access.AllowedAsync(Constants.Permissions.DeviceView);
        await using var db = await factory.CreateContextAsync();
        var now = DateTime.UtcNow;
        var links = await db.Set<NetworkDependency>().AsNoTracking()
            .Where(l => l.TargetId != null || includeDevices && canView).ToListAsync();
        var blocked = (await NetworkDependencies.ReadAsync(db, now, default, links)).Blocked;
        var unavailable = await NetworkAssignments.Unavailable(db, now).ToHashSetAsync();
        // Only fetch health fields. Inventory, interface payloads and credential bindings stay out of the map.
        var targets = await db.Set<NetworkTarget>().Select(n => new
            { n.Id, n.Name, n.Address, n.DeviceType, n.Enabled, n.CheckRevision }).ToDictionaryAsync(n => -n.Id);
        var checks = await (from t in NetworkAssignments.Targets(db)
            join m in db.Set<MonitorDefinition>() on t.MonitorId equals m.Id
            select new { t.DeviceId, m.Id, m.SampleSeconds, m.Revision, m.Type }).Distinct().ToListAsync();
        var states = await db.Set<NetworkCheckState>().Select(s => new
            { s.TargetId, s.MonitorId, s.TargetRevision, s.MonitorRevision, s.CheckedUtc, s.Healthy })
            .ToDictionaryAsync(s => (-s.TargetId, s.MonitorId));
        var results = checks.ToDictionary(c => (c.DeviceId, c.Id), c =>
            !blocked.Contains(c.DeviceId) && !unavailable.Contains(c.DeviceId) &&
            targets.TryGetValue(c.DeviceId, out var n) && states.TryGetValue((c.DeviceId, c.Id), out var s) &&
            s.TargetRevision == n.CheckRevision && s.MonitorRevision == c.Revision &&
            s.CheckedUtc >= now.AddSeconds(-2 * c.SampleSeconds - 30) ? s.Healthy : null);
        var byTarget = results.ToLookup(r => r.Key.DeviceId, r => r.Value);
        var nodes = targets.Select(t => new MapNode(t.Key, t.Value.Name, t.Value.Address, t.Value.DeviceType,
            TargetHealth(t.Value.Enabled, blocked.Contains(t.Key), byTarget[t.Key]))).ToList();
        if (includeDevices && canView)
        {
            var ids = links.Where(l => l.DeviceId.HasValue).Select(l => l.DeviceId!.Value).Distinct().ToArray();
            var open = db.Set<MonitorIncident>().Where(a => a.ClosedUtc == null);
            var devices = await DeviceGroupMembershipQuery.AllDevices(db).Where(d => ids.Contains(d.Id))
                .Select(d => new { d.Id, d.Name, d.AgentPlatform,
                    Critical = open.Any(a => a.DeviceId == d.Id && a.Severity == MonitorSeverity.Critical),
                    Alert = open.Any(a => a.DeviceId == d.Id) }).ToListAsync();
            nodes.AddRange(devices.Select(d => new MapNode(d.Id, d.Name, d.AgentPlatform.ToString(), null,
                blocked.Contains(d.Id) ? "Unreachable" : d.Critical ? "HealthCritical" :
                d.Alert ? "HealthWarning" : "HealthNoAlerts")));
        }
        var monitorIds = links.Select(l => l.MonitorId).Distinct().ToArray();
        var monitors = await db.Set<MonitorDefinition>().Where(m => monitorIds.Contains(m.Id))
            .Select(m => new { m.Id, m.Name, m.Type }).ToDictionaryAsync(m => m.Id);
        var visible = nodes.Select(n => n.Id).ToHashSet();
        var edges = new List<MapLink>();
        foreach (var link in links)
        {
            var parent = -link.ParentId;
            var child = link.DeviceId ?? -link.TargetId!.Value;
            if (!visible.Contains(child) || !targets.ContainsKey(parent) || !monitors.TryGetValue(link.MonitorId, out var m)) continue;
            var status = blocked.Contains(parent) ? "Unreachable" :
                !targets[parent].Enabled ? "Disabled" : !NetworkDependencies.IsAvailability(m.Type) ? "Unknown" :
                results.GetValueOrDefault((parent, m.Id)) switch { true => "Healthy", false => "Failed", null => "Unknown" };
            edges.Add(new(parent, child, m.Name, status));
        }
        return ServiceResult<NetworkMap>.Ok(new(nodes, edges, canView, now));
    }, logger);
}
