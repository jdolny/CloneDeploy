using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal static class AlertLifecycle
{
    // All writers of incident state use the same per-device transaction lock as agent reports.
    internal static Task LockAsync(CloneDeployDbContext db, int deviceId, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(682947234, {deviceId})", ct);

    internal sealed class Target
    {
        public int ProfileId { get; init; }
        public int DeviceId { get; init; }
        public string DeviceName { get; init; } = "";
        public int MonitorId { get; init; }
        public Guid Revision { get; init; }
    }

    private static MonitorType[] For(string platform) => MonitorCatalog.Entries.Where(s => s.Platforms.Contains(platform))
        .Select(s => s.Type).ToArray();
    private static readonly MonitorType[] WindowsChecks = For(AgentPlatform.Windows);
    private static readonly MonitorType[] MacChecks = For(AgentPlatform.MacOS);
    private static readonly MonitorType[] LinuxChecks = For(AgentPlatform.Linux);

    internal static IQueryable<Target> Targets(CloneDeployDbContext db) =>
        from p in db.Set<MonitoringProfile>()
        where !p.Network && p.Enabled
        from m in p.Monitors
        from d in DeviceGroupMembershipQuery.AllDevices(db)
        where (d.AgentPlatform == AgentPlatform.Windows && WindowsChecks.Contains(m.Type) ||
               d.AgentPlatform == AgentPlatform.MacOS && MacChecks.Contains(m.Type) ||
               d.AgentPlatform == AgentPlatform.Linux && LinuxChecks.Contains(m.Type)) &&
              (m.Type != MonitorType.Script ||
               d.AgentPlatform == AgentPlatform.Windows && m.WindowsScriptId != null ||
               d.AgentPlatform == AgentPlatform.Linux && m.LinuxScriptId != null ||
               d.AgentPlatform == AgentPlatform.MacOS && m.MacScriptId != null) &&
              ((d.AgentPlatform == AgentPlatform.Windows && (p.Platforms & PolicyPlatforms.Windows) != 0) ||
               (d.AgentPlatform == AgentPlatform.Linux && (p.Platforms & PolicyPlatforms.Linux) != 0) ||
               (d.AgentPlatform == AgentPlatform.MacOS && (p.Platforms & PolicyPlatforms.MacOS) != 0)) &&
              (p.Devices.Any(x => x.Id == d.Id) || p.Groups.Any(g => g.Type == DeviceGroupType.AllDevices ||
                  db.DeviceGroupMemberships.Any(x => x.DeviceGroupId == g.Id && x.DeviceId == d.Id)))
        select new Target { ProfileId = p.Id, DeviceId = d.Id, DeviceName = d.Name, MonitorId = m.Id, Revision = m.Revision };

    internal static async Task<bool> MaintenanceAsync(CloneDeployDbContext db, MonitorIncident alert,
        IEnumerable<MonitorMaintenance> windows, DateTime now, CancellationToken ct)
    {
        var current = windows.Where(w => w.Includes(now)).ToArray();
        if (current.Length == 0) return false;
        if (await MonitoringScopes.MaintainedResources(db, current).ContainsAsync(alert.DeviceId, ct)) return true;
        var profiles = current.SelectMany(w => w.ProfileIds).Distinct().ToArray();
        return profiles.Length > 0 && await NetworkAssignments.All(db).AnyAsync(t => t.DeviceId == alert.DeviceId &&
            t.MonitorId == alert.MonitorId && profiles.Contains(t.ProfileId), ct);
    }

    internal static async Task RetireAsync(CloneDeployDbContext db, MonitorIncident alert, DateTime now, CancellationToken ct)
    {
        alert.Flapping = false;
        alert.Retired = true;
        alert.ClosedUtc = alert.ChangedUtc = now;
        alert.Record(AlertEventKind.Retired, now);
        if (alert.DeviceId > 0 && alert.MonitorId > 0)
        {
            var state = await db.Set<ActiveMonitorAlert>().FindAsync([alert.DeviceId, alert.MonitorId], ct);
            if (state != null) db.Remove(state);
        }
        await db.SaveChangesAsync(ct);
    }

    internal static async Task ApplyAsync(CloneDeployDbContext db, int deviceId, string deviceName, int monitorId,
        string name, Guid revision, DateTime at, MonitorSeverity? level, double? value, CancellationToken ct,
        string? detail = null, string? fileHash = null, string? unit = null)
    {
        var alert = await db.Set<MonitorIncident>().SingleOrDefaultAsync(a => a.DeviceId == deviceId &&
            a.MonitorId == monitorId && a.ClosedUtc == null, ct);
        if (alert != null && (alert.Revision != revision ||
            alert.BaselineAcceptedUtc != null && fileHash != null && fileHash != alert.FileHash && at > alert.ChangedUtc))
        {
            await RetireAsync(db, alert, at, ct);
            alert = null;
        }
        AlertEventKind kind;
        var startedFlapping = false;
        if (alert == null)
        {
            if (level == null) return;
            var previous = await db.Set<MonitorIncident>().Where(a => a.DeviceId == deviceId &&
                a.MonitorId == monitorId && a.Revision == revision && !a.Retired)
                .OrderByDescending(a => a.ChangedUtc).FirstOrDefaultAsync(ct);
            if (previous?.ClosedUtc >= at) return;
            alert = new MonitorIncident { DeviceId = deviceId, MonitorId = monitorId, DeviceName = deviceName,
                MonitorName = name, ValueUnit = unit, Revision = revision, StartedUtc = at };
            if (monitorId > 0)
                alert.CheckType = await db.Set<MonitorDefinition>().Where(m => m.Id == monitorId)
                    .Select(m => (MonitorType?)m.Type).SingleOrDefaultAsync(ct);
            startedFlapping = await FlappingDetection.OpenAsync(db, alert, previous, ct);
            db.Add(alert);
            kind = AlertEventKind.Opened;
        }
        else
        {
            if (at < alert.ChangedUtc) return;
            if (level != null && level <= alert.Severity)
            {
                if (fileHash != null && fileHash != alert.FileHash)
                {
                    alert.FileHash = fileHash;
                    alert.ChangedUtc = at;
                    alert.Record(AlertEventKind.BaselineChanged, at, detail);
                    await db.SaveChangesAsync(ct);
                }
                return;
            }
            kind = level == null ? AlertEventKind.Recovered : AlertEventKind.Escalated;
            if (level == null) alert.ClosedUtc = at;
        }
        if (fileHash != null) alert.FileHash = fileHash;
        alert.Value = value;
        alert.ChangedUtc = at;
        alert.Severity = level ?? alert.Severity;
        var windows = await db.Set<MonitorMaintenance>().AsNoTracking().Where(w => w.Enabled).ToArrayAsync(ct);
        alert.InMaintenance = await MaintenanceAsync(db, alert, windows, at, ct);
        if (deviceId > 0 && kind == AlertEventKind.Opened && !alert.InMaintenance)
            alert.PendingRemediation = await db.Set<DeviceRemediation>().Where(p => p.DeviceId == deviceId &&
                p.MonitorId == monitorId && p.Automatic && p.MonitorRevision == revision)
                .Select(p => (Guid?)p.Revision).SingleOrDefaultAsync(ct);
        alert.Record(kind, at, detail, notify: !alert.Flapping);
        if (startedFlapping)
            alert.Record(AlertEventKind.Flapping, at, "Repeated openings detected. Notifications paused until stable.", notify: true);
        if (deviceId < 0 || monitorId == 0)
        {
            await db.SaveChangesAsync(ct);
            return;
        }
        var state = await db.Set<ActiveMonitorAlert>().FindAsync([deviceId, monitorId], ct);
        if (level == null)
        {
            if (state != null) db.Remove(state);
        }
        else
        {
            if (state == null)
            {
                state = new ActiveMonitorAlert { DeviceId = deviceId, MonitorId = monitorId };
                db.Add(state);
            }
            state.Revision = revision;
            state.ObservedUtc = at;
            state.Severity = level.Value;
        }
        // A batch may contain several transitions for the same check.
        await db.SaveChangesAsync(ct);
    }
}
