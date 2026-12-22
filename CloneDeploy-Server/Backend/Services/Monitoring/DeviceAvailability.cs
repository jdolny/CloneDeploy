using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal static class DeviceAvailability
{
    // Negative values here are reserved for built-in modes, outside the range of temporary editor IDs.
    internal const int Automatic = int.MinValue;
    internal const int PingOnly = int.MinValue + 1;
    internal const int SnmpOnly = int.MinValue + 2;
    internal const int None = 0;
    internal static bool UsesPing(int? selection) => selection is Automatic or PingOnly;

    internal static bool IsPingThreshold(int? selection, MonitorType type, string? detail) =>
        UsesPing(selection) && type == MonitorType.Ping && detail is "SlowResponse" or "ExcessLoss";

    internal static IQueryable<int> Online(CloneDeployDbContext db, DateTime now)
    {
        var cutoff = now - AgentConnectionService.PresenceLifetime;
        var certificates = AgentConnectionService.ActiveCertificates(db, now);
        var online = db.SocketConnections.Where(s => s.LastSeenAtUtc > cutoff &&
            certificates.Any(c => c.Id == s.AgentCertificateId && c.DeviceId == s.DeviceId));
        return db.Devices.Where(d => d.LastCheckinAtUtc > cutoff || online.Any(s => s.DeviceId == d.Id)).Select(d => d.Id);
    }

    internal sealed record Gate(int TargetId, int MonitorId, bool? Healthy, bool Pending, DateTime? CheckedUtc);

    // Select one effective check per device. Excluded, detached and disabled checks cannot block polling.
    internal static async Task<List<Gate>> GatesAsync(CloneDeployDbContext db, DateTime now, CancellationToken ct,
        int? onlyTarget = null, int[]? scope = null)
    {
        var types = NetworkDependencies.Availability;
        var assignments = NetworkAssignments.Targets(db);
        if (scope != null) assignments = assignments.Where(a => scope.Contains(-a.DeviceId));
        var rows = await (from a in assignments
            join n in db.Set<NetworkTarget>() on -a.DeviceId equals n.Id
            join m in db.Set<MonitorDefinition>() on a.MonitorId equals m.Id
            where !n.IsService && (onlyTarget == null || n.Id == onlyTarget) && types.Contains(m.Type) &&
                (n.AvailabilityCheckId == SnmpOnly ? m.Type == MonitorType.SnmpSystem :
                    n.AvailabilityCheckId == null || n.AvailabilityCheckId == Automatic || n.AvailabilityCheckId == PingOnly
                        ? m.Type == MonitorType.Ping : n.AvailabilityCheckId == m.Id)
            join state in db.Set<NetworkCheckState>() on new { TargetId = n.Id, MonitorId = m.Id }
                equals new { state.TargetId, state.MonitorId } into states
            from s in states.DefaultIfEmpty()
            select new { TargetId = n.Id, MonitorId = m.Id, m.SampleSeconds, s.CheckedUtc, n.AvailabilityCheckId, m.Type, s.Detail,
                Current = s != null && s.TargetRevision == n.CheckRevision && s.MonitorRevision == m.Revision,
                s.Healthy, Pending = s == null || s.NextUtc <= now || s.Lease != Guid.Empty })
            .ToListAsync(ct);
        return rows.OrderBy(r => r.MonitorId).DistinctBy(r => r.TargetId)
            .Select(r => new Gate(r.TargetId, r.MonitorId,
                r.Current && r.CheckedUtc >= now.AddSeconds(-2 * r.SampleSeconds - 30) ? IsPingThreshold(r.AvailabilityCheckId, r.Type, r.Detail) ? true : r.Healthy : null,
                !r.Current || r.Pending, r.Current ? r.CheckedUtc : null)).ToList();
    }

    internal static string Status(bool enabled, bool blocked, bool probeUnavailable, Gate? gate, IEnumerable<bool?> checks)
    {
        if (!enabled) return "Disabled";
        if (blocked) return "Unreachable";
        if (probeUnavailable) return "Unknown";
        if (gate != null) return gate.Healthy switch
        {
            true => "AvailabilityOnline", false => "AvailabilityOffline", null => "Unknown"
        };
        // A single failed service cannot establish that the whole device is offline.
        return checks.Any(x => x == true) ? "AvailabilityOnline" : "Unknown";
    }

    internal static async Task<HashSet<(int Device, int Monitor)>> SuppressedAsync(CloneDeployDbContext db,
        DateTime now, int[] subjects, CancellationToken ct)
    {
        var suppressed = new HashSet<(int, int)>();
        if (subjects.Any(id => id > 0))
        {
            var online = Online(db, now);
            var offlineChecks = db.Set<MonitorDefinition>().Where(m => m.Type == MonitorType.DeviceOffline).Select(m => m.Id);
            var managed = await db.Set<MonitorIncident>().Where(a => subjects.Contains(a.DeviceId) && a.DeviceId > 0 &&
                a.MonitorId > 0 && !offlineChecks.Contains(a.MonitorId) && !online.Contains(a.DeviceId) &&
                AlertLifecycle.Targets(db).Any(t => t.DeviceId == a.DeviceId && offlineChecks.Contains(t.MonitorId)))
                .Select(a => new { a.DeviceId, a.MonitorId }).Distinct().ToListAsync(ct);
            foreach (var a in managed) suppressed.Add((a.DeviceId, a.MonitorId));
        }
        if (subjects.Any(id => id < 0))
        {
            var down = (await GatesAsync(db, now, ct)).Where(g => g.Healthy == false).ToDictionary(g => g.TargetId);
            var states = await db.Set<NetworkCheckState>().Where(s => subjects.Contains(-s.TargetId))
                .Select(s => new { s.TargetId, s.MonitorId, s.AwaitingRecheck }).ToListAsync(ct);
            foreach (var s in states)
                if (s.AwaitingRecheck || down.TryGetValue(s.TargetId, out var gate) && gate.MonitorId != s.MonitorId)
                    suppressed.Add((-s.TargetId, s.MonitorId));
            var ports = await db.Set<PortAlertRule>().Where(r => subjects.Contains(-r.Watch.TargetId))
                .Select(r => new { r.Watch.TargetId, r.Id, r.Watch.AwaitingRecheck }).ToListAsync(ct);
            foreach (var r in ports)
                if (r.AwaitingRecheck || down.ContainsKey(r.TargetId)) suppressed.Add((-r.TargetId, -r.Id));
        }
        return suppressed;
    }
}
