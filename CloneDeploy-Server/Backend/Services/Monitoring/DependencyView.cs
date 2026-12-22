using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed record DependencyNode(int Id, string Name, string Status, int Parents, int Children);
public sealed record DependencyLink(int Parent, int Child, string Monitor, string Status);
public sealed record DependencyView(Dictionary<int, DependencyNode> Nodes, List<DependencyLink> Links);

public sealed partial class MonitoringAdministration
{
    public Task<ServiceResult<DependencyView>> DependencyViewAsync(int subject,
        int[] upstream, int[] downstream) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<DependencyView>.Fail(Forbidden);
        var canView = await access.AllowedAsync(Constants.Permissions.DeviceView);
        if (subject == 0 || subject > 0 && !canView) return ServiceResult<DependencyView>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var now = DateTime.UtcNow;
        var links = await db.Set<NetworkDependency>().AsNoTracking()
            .Where(l => l.TargetId != null || canView).ToListAsync();
        // Only load health and names for the selected subject and open branches.
        var parents = links.ToLookup(l => l.DeviceId ?? -l.TargetId!.Value);
        var children = links.ToLookup(l => -l.ParentId);
        var selected = new HashSet<NetworkDependency>();
        var subjects = new HashSet<int> { subject };
        void Collect(bool up, HashSet<int> expanded)
        {
            var pending = new Stack<int>();
            var seen = new HashSet<int>();
            pending.Push(subject);
            while (pending.TryPop(out var id))
            {
                if (!seen.Add(id)) continue;
                foreach (var link in up ? parents[id] : children[id])
                {
                    selected.Add(link);
                    var next = up ? -link.ParentId : link.DeviceId ?? -link.TargetId!.Value;
                    subjects.Add(next);
                    if (expanded.Contains(next)) pending.Push(next);
                }
            }
        }
        Collect(true, upstream.ToHashSet());
        Collect(false, downstream.ToHashSet());
        if (selected.Count == 0) return ServiceResult<DependencyView>.Ok(new([], []));
        var networkIds = subjects.Where(x => x < 0).Select(x => -x).ToArray();
        var blocked = (await NetworkDependencies.ReadAsync(db, now, default, links)).Blocked;
        var unavailable = await NetworkAssignments.Unavailable(db, now).ToHashSetAsync();
        var targets = await db.Set<NetworkTarget>().Where(n => networkIds.Contains(n.Id)).Select(n => new
            { n.Id, n.Name, n.Enabled, n.CheckRevision, n.AvailabilityCheckId }).ToDictionaryAsync(n => -n.Id);
        var checks = await (from t in NetworkAssignments.Targets(db)
            join m in db.Set<MonitorDefinition>() on t.MonitorId equals m.Id
            where networkIds.Contains(-t.DeviceId)
            select new { t.DeviceId, m.Id, m.SampleSeconds, m.Revision, m.Type, m.AutomaticSnmp }).Distinct().ToListAsync();
        var states = await db.Set<NetworkCheckState>().Where(s => networkIds.Contains(s.TargetId)).Select(s => new
            { s.TargetId, s.MonitorId, s.TargetRevision, s.MonitorRevision, s.CheckedUtc, s.Healthy, s.Detail })
            .ToDictionaryAsync(s => (-s.TargetId, s.MonitorId));
        var results = checks.ToDictionary(c => (c.DeviceId, c.Id), c =>
            !blocked.Contains(c.DeviceId) && !unavailable.Contains(c.DeviceId) &&
            targets.TryGetValue(c.DeviceId, out var n) && states.TryGetValue((c.DeviceId, c.Id), out var s) &&
            s.TargetRevision == n.CheckRevision && s.MonitorRevision == c.Revision &&
            s.CheckedUtc >= now.AddSeconds(-2 * c.SampleSeconds - 30) ? DeviceAvailability.IsPingThreshold(n.AvailabilityCheckId, c.Type, s.Detail) ? true : HealthResult(c.AutomaticSnmp, s.Healthy) : null);
        var gates = (await DeviceAvailability.GatesAsync(db, now, default, scope: networkIds)).ToDictionary(g => -g.TargetId);
        var byTarget = results.ToLookup(r => r.Key.DeviceId, r => r.Value);
        var alerts = await NetworkAlertsAsync(db, networkIds, default);
        var nodes = targets.Select(t =>
        {
            var availability = DeviceAvailability.Status(t.Value.Enabled, blocked.Contains(t.Key), unavailable.Contains(t.Key),
                gates.GetValueOrDefault(t.Key), byTarget[t.Key]);
            var health = TargetHealth(availability, byTarget[t.Key], alerts.GetValueOrDefault(t.Key));
            return new DependencyNode(t.Key, t.Value.Name, HealthKey(health), parents[t.Key].Count(), children[t.Key].Count());
        }).ToList();
        var ids = subjects.Where(x => x > 0).ToArray();
        if (canView && ids.Length != 0)
        {
            var devices = await ManagedHealth(db, now, blocked.Where(id => id > 0).ToArray())
                .Where(d => ids.Contains(d.Id)).ToListAsync();
            nodes.AddRange(devices.Select(d => new DependencyNode(d.Id, d.Name, HealthKey(d.Health), parents[d.Id].Count(), 0)));
        }
        var monitorIds = selected.Select(l => l.MonitorId).Distinct().ToArray();
        var monitors = await db.Set<MonitorDefinition>().Where(m => monitorIds.Contains(m.Id))
            .Select(m => new { m.Id, m.Name, m.Type }).ToDictionaryAsync(m => m.Id);
        var visible = nodes.Select(n => n.Id).ToHashSet();
        var edges = new List<DependencyLink>();
        foreach (var link in selected)
        {
            var parent = -link.ParentId;
            var child = link.DeviceId ?? -link.TargetId!.Value;
            if (!visible.Contains(child) || !targets.ContainsKey(parent) || !monitors.TryGetValue(link.MonitorId, out var m)) continue;
            var status = blocked.Contains(parent) ? "Unreachable" :
                !targets[parent].Enabled ? "Disabled" : !NetworkDependencies.IsAvailability(m.Type) ? "Unknown" :
                results.GetValueOrDefault((parent, m.Id)) switch { true => "Healthy", false => "Failed", null => "Unknown" };
            edges.Add(new(parent, child, m.Name, status));
        }
        return ServiceResult<DependencyView>.Ok(new(nodes.ToDictionary(n => n.Id), edges));
    }, logger);
}
