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
        from m in p.Monitors where Types.Contains(m.Type)
        select new AlertLifecycle.Target { ProfileId = p.Id, DeviceId = -n.Id, DeviceName = n.Name,
            MonitorId = m.Id, Revision = m.Revision };

    internal static IQueryable<AlertLifecycle.Target> Probes(CloneDeployDbContext db) =>
        from n in db.Set<NetworkTarget>() where n.Enabled && n.ProbeId != null
        from p in n.Profiles where p.Enabled && p.Network && p.Monitors.Any()
        select new AlertLifecycle.Target { ProfileId = p.Id, DeviceId = n.Probe!.DeviceId,
            DeviceName = n.Probe.Device.Name, MonitorId = 0, Revision = n.Probe.Revision };

    internal static IQueryable<AlertLifecycle.Target> All(CloneDeployDbContext db) =>
        AlertLifecycle.Targets(db).Concat(Targets(db)).Concat(Probes(db));

    internal static IQueryable<int> Unavailable(CloneDeployDbContext db, DateTime now)
    {
        var cutoff = now.AddSeconds(-90);
        return db.Set<NetworkTarget>().Where(t => t.Probe != null &&
            (t.Probe.MissingSinceUtc != null || t.Probe.ConfirmedUtc == null || t.Probe.ConfirmedUtc <= cutoff))
            .Select(t => -t.Id);
    }
}
