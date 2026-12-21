using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal static class NetworkAssignments
{
    internal static readonly MonitorType[] Types = MonitorCatalog.Entries.Where(x => x.Category == MonitorCategory.Network)
        .Select(x => x.Type).ToArray();

    // Incident keys reserve negative subject ids for network targets and monitor zero for probe health.
    // Both database identity sequences start at one. No synthetic device or monitor records are created.
    internal static IQueryable<AlertLifecycle.Target> Targets(CloneDeployDbContext db) =>
        from n in db.Set<NetworkTarget>() where n.Enabled
        from p in n.Profiles where p.Enabled && p.Network
        from m in p.Monitors where Types.Contains(m.Type) && (p.DirectCheckId != null || !n.ExcludedChecks.Contains(m.Id))
        select new AlertLifecycle.Target { ProfileId = p.Id, DeviceId = -n.Id, DeviceName = n.Name,
            MonitorId = m.Id, Revision = m.Revision };

    internal static IQueryable<AlertLifecycle.Target> Probes(CloneDeployDbContext db) =>
        from n in db.Set<NetworkTarget>() where n.Enabled && n.ProbeId != null
        from p in n.Profiles where p.Enabled && p.Network && p.Monitors.Any(m => p.DirectCheckId != null || !n.ExcludedChecks.Contains(m.Id))
        select new AlertLifecycle.Target { ProfileId = p.Id, DeviceId = n.Probe!.DeviceId,
            DeviceName = n.Probe.Device.Name, MonitorId = 0, Revision = n.Probe.Revision };

    // A negative monitor id identifies an independent per-port alert rule.
    internal static IQueryable<AlertLifecycle.Target> Ports(CloneDeployDbContext db) =>
        from r in db.Set<PortAlertRule>()
        let w = r.Watch
        let n = w.Target
        where w.Enabled && n.Enabled && n.SnmpCredentialId != null && w.Address == n.Address && w.SnmpPort == n.SnmpPort
        from p in n.Profiles where p.Enabled && p.Network && p.Monitors.Any(m => m.Type == MonitorType.SnmpSystem && (p.DirectCheckId != null || !n.ExcludedChecks.Contains(m.Id)))
        select new AlertLifecycle.Target { ProfileId = p.Id, DeviceId = -n.Id, DeviceName = n.Name,
            MonitorId = -r.Id, Revision = w.Revision };

    internal static IQueryable<AlertLifecycle.Target> All(CloneDeployDbContext db) =>
        AlertLifecycle.Targets(db).Concat(Targets(db)).Concat(Probes(db)).Concat(Ports(db));

    internal static IQueryable<int> Unavailable(CloneDeployDbContext db, DateTime now)
    {
        var cutoff = now.AddSeconds(-90);
        return db.Set<NetworkTarget>().Where(t => t.Probe != null &&
            (t.Probe.MissingSinceUtc != null || t.Probe.ConfirmedUtc == null || t.Probe.ConfirmedUtc <= cutoff))
            .Select(t => -t.Id);
    }
}
