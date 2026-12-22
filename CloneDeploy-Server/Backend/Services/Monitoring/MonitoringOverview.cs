using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public enum MonitoringHealth { NoAlerts, Warning, Critical, Unreachable, Unknown, Offline, Disabled }
public sealed record MonitoredDevice(int Id, string Name, string Platform, MonitoringHealth Health, int Alerts, bool Offline)
{
    public Dictionary<MonitorType, double> Metrics { get; } = [];
}
public sealed record NetworkSummary(int Id, string Name, MonitoringHealth Health, int Alerts, bool IsService, string Availability)
{
    public bool HasAlert => Health is MonitoringHealth.Warning or MonitoringHealth.Critical;
}
public sealed record DashboardUsage(int DeviceId, string Name, double Value);
public sealed record MonitoringOverview(Dictionary<MonitoringHealth, int> Counts, List<MonitoredDevice> Devices,
    int Matching, List<MonitorIncident> Active, List<MonitorIncident> Recoveries, bool CanViewDevices, DateTime AsOfUtc)
{
    public Dictionary<DashboardCard, List<MonitorIncident>> Security { get; init; } = [];
    public Dictionary<DashboardCard, List<DashboardUsage>> Highest { get; init; } = [];
    public List<NetworkSummary> Network { get; init; } = [];
}
public sealed record MetricPoint(DateTime AtUtc, double? Average, double? Minimum, double? Maximum, int Samples);
public sealed record MonitorSeries(int Id, string Name, MonitorType Type, int IntervalSeconds, List<MetricPoint> Points, string? Unit = null);
public enum DeviceMonitoringSection { Checks, Alerts, Performance, All }
public sealed record DeviceCheckAlert(int MonitorId, MonitorSeverity Severity);
public sealed record DeviceMonitoring(DateTime StartUtc, DateTime EndUtc, List<string> Profiles,
    List<MonitorDefinition> Definitions, List<MonitorIncident> Active, List<MonitorIncident> Recent, List<MonitorSeries> Charts)
{
    public Dictionary<int, bool> ThresholdExceeded { get; init; } = [];
    public List<DeviceCheckAlert> CheckAlerts { get; init; } = [];
    public Dictionary<int, List<string?>> Sources { get; init; } = [];
    public ILookup<int, string>? Inherited { get; init; }
}

public sealed partial class MonitoringAdministration
{
    private sealed record OpenAlerts(int Count, bool Critical);

    private static Task<Dictionary<int, OpenAlerts>> NetworkAlertsAsync(CloneDeployDbContext db, int[]? scope, CancellationToken ct)
    {
        var open = db.Set<MonitorIncident>().Where(a => a.DeviceId < 0 && a.ClosedUtc == null);
        if (scope != null) open = open.Where(a => scope.Contains(-a.DeviceId));
        return open.GroupBy(a => a.DeviceId)
            .Select(g => new { Id = g.Key, Count = g.Count(), Critical = g.Any(a => a.Severity == MonitorSeverity.Critical) })
            .ToDictionaryAsync(a => a.Id, a => new OpenAlerts(a.Count, a.Critical), ct);
    }

    // Inventory collection has no alert rule. An unsuccessful collection supplies no health result.
    private static bool? HealthResult(bool automaticSnmp, bool? result) =>
        automaticSnmp && result == false ? null : result;

    // A fresh threshold violation is a check result. Only the alert lifecycle applies duration and recovery.
    private static MonitoringHealth TargetHealth(string availability, IEnumerable<bool?> results, OpenAlerts? alerts) =>
        availability switch
        {
            "Disabled" => MonitoringHealth.Disabled,
            "Unreachable" => MonitoringHealth.Unreachable,
            "AvailabilityOffline" => MonitoringHealth.Offline,
            _ when alerts != null => alerts.Critical ? MonitoringHealth.Critical : MonitoringHealth.Warning,
            _ when !results.Any() || results.Any(r => r == null) => MonitoringHealth.Unknown,
            _ => MonitoringHealth.NoAlerts
        };

    internal static string HealthKey(MonitoringHealth health) => health switch
    {
        MonitoringHealth.NoAlerts => "Healthy",
        MonitoringHealth.Offline => "AvailabilityOffline",
        MonitoringHealth.Warning or MonitoringHealth.Critical => "Health" + health,
        _ => health.ToString()
    };

    private sealed class ManagedStatus
    {
        public int Id { get; init; }
        public required string Name { get; init; }
        public required string AgentPlatform { get; init; }
        public MonitoringHealth Health { get; init; }
        public bool Offline { get; init; }
    }

    private static IQueryable<ManagedStatus> ManagedHealth(CloneDeployDbContext db, DateTime now, int[] unreachable)
    {
        var open = db.Set<MonitorIncident>().Where(a => a.ClosedUtc == null);
        var online = DeviceAvailability.Online(db, now);
        return DeviceGroupMembershipQuery.AllDevices(db).Select(d => new ManagedStatus
        {
            Id = d.Id, Name = d.Name, AgentPlatform = d.AgentPlatform, Offline = !online.Contains(d.Id),
            Health = unreachable.Contains(d.Id) ? MonitoringHealth.Unreachable :
                open.Any(a => a.DeviceId == d.Id && a.CheckType == MonitorType.DeviceOffline) ? MonitoringHealth.Offline :
                open.Any(a => a.DeviceId == d.Id && a.Severity == MonitorSeverity.Critical) ? MonitoringHealth.Critical :
                open.Any(a => a.DeviceId == d.Id) ? MonitoringHealth.Warning :
                online.Contains(d.Id) ? MonitoringHealth.NoAlerts : MonitoringHealth.Unknown
        });
    }

    public Task<ServiceResult<MonitoringOverview>> OverviewAsync(string? search, MonitoringHealth? health,
        int page, int size, CancellationToken ct, bool dashboard = false, IReadOnlySet<DashboardCard>? cards = null) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<MonitoringOverview>.Fail(Forbidden);
        var canView = await access.AllowedAsync(Constants.Permissions.DeviceView);
        await using var db = await factory.CreateContextAsync();
        var now = DateTime.UtcNow;
        var types = MonitorCatalog.Entries.Where(s => s.AgentCheck || s.Type == MonitorType.DeviceOffline)
            .Select(s => s.Type).ToArray();
        var supported = db.Set<MonitorDefinition>().Where(m => types.Contains(m.Type)).Select(m => m.Id);
        var targets = AlertLifecycle.Targets(db).Where(t => supported.Contains(t.MonitorId)).Select(t => t.DeviceId);
        var incidents = db.Set<MonitorIncident>().AsNoTracking();
        var open = incidents.Where(a => a.ClosedUtc == null);
        bool Show(DashboardCard card) => cards == null || cards.Contains(card);
        var networkNeeded = dashboard && (Show(DashboardCard.Health) || Show(DashboardCard.Unreachable) || Show(DashboardCard.FailedServices));
        var dependencies = cards == null || networkNeeded || Show(DashboardCard.Active);
        List<NetworkDependency> links = dependencies ? await db.Set<NetworkDependency>().AsNoTracking().ToListAsync(ct) : [];
        HashSet<int> blocked = dependencies ? (await NetworkDependencies.ReadAsync(db, now, ct, links)).Blocked : [];
        var unreachable = blocked.Where(id => id > 0).ToArray();
        var devices = ManagedHealth(db, now, unreachable).Where(d => targets.Contains(d.Id));
        var counts = Show(DashboardCard.Health) ? await devices.GroupBy(d => d.Health).Select(g => new { Health = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Health, g => g.Count, ct) : new Dictionary<MonitoringHealth, int>();
        // The home dashboard needs managed-device rows only for the unreachable list.
        if (cards != null) devices = devices.Where(d => unreachable.Contains(d.Id));
        if (health != null) devices = devices.Where(d => d.Health == health);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = "%" + search.Trim() + "%";
            devices = devices.Where(d => EF.Functions.ILike(d.Name, pattern));
        }
        var total = string.IsNullOrWhiteSpace(search)
            ? (health == null ? counts.Values.Sum() : counts.GetValueOrDefault(health.Value))
            : await devices.CountAsync(ct);
        size = Math.Clamp(size, 1, 100);
        List<MonitoredDevice> rows = Show(DashboardCard.Unreachable) ? await devices.OrderByDescending(d => d.Health).ThenBy(d => d.Name).ThenBy(d => d.Id)
            .Skip(Math.Max(0, page) * size).Take(size)
            .Select(d => new MonitoredDevice(d.Id, d.Name, d.AgentPlatform, d.Health,
                open.Count(a => a.DeviceId == d.Id), d.Offline)).ToListAsync(ct) : [];
        var network = new List<NetworkSummary>();
        if (networkNeeded)
        {
            var unavailable = await NetworkAssignments.Unavailable(db, now).ToHashSetAsync(ct);
            var gates = (await DeviceAvailability.GatesAsync(db, now, ct)).ToDictionary(g => g.TargetId);
            var states = await (from a in NetworkAssignments.Targets(db)
                join n in db.Set<NetworkTarget>() on -a.DeviceId equals n.Id
                join m in db.Set<MonitorDefinition>() on a.MonitorId equals m.Id
                join s in db.Set<NetworkCheckState>() on new { TargetId = n.Id, MonitorId = m.Id }
                    equals new { s.TargetId, s.MonitorId } into all
                from s in all.DefaultIfEmpty()
                select new { n.Id, n.Name, n.IsService, m.SampleSeconds, m.AutomaticSnmp, s.CheckedUtc,
                    Healthy = s.TargetRevision == n.CheckRevision && s.MonitorRevision == m.Revision ? s.Healthy : null })
                .ToListAsync(ct);
            var alerts = await NetworkAlertsAsync(db, null, ct);
            foreach (var group in states.GroupBy(s => s.Id))
            {
                var alert = alerts.GetValueOrDefault(-group.Key);
                var results = group.Select(s => !unavailable.Contains(-group.Key) &&
                    s.CheckedUtc >= now.AddSeconds(-2 * s.SampleSeconds - 30) ? HealthResult(s.AutomaticSnmp, s.Healthy) : null).ToArray();
                var availability = DeviceAvailability.Status(true, blocked.Contains(-group.Key), unavailable.Contains(-group.Key),
                    gates.GetValueOrDefault(group.Key), results);
                var h = TargetHealth(availability, results, alert);
                counts[h] = counts.GetValueOrDefault(h) + 1;
                if ((health == null || health == h) && (cards == null ||
                    Show(DashboardCard.Unreachable) && h == MonitoringHealth.Unreachable ||
                    Show(DashboardCard.FailedServices) && group.First().IsService && h is MonitoringHealth.Warning or MonitoringHealth.Critical))
                    network.Add(new(group.Key, group.First().Name, h, alert?.Count ?? 0, group.First().IsService, availability));
            }
        }
        else if (rows.Count != 0)
        {
            var ids = rows.Select(r => r.Id).ToArray();
            var assigned = AlertLifecycle.Targets(db);
            var latest = await (from r in db.Set<MonitorReading>()
                join m in db.Set<MonitorDefinition>() on new { Id = r.MonitorId, r.Revision } equals new { m.Id, m.Revision }
                where ids.Contains(r.DeviceId) && r.ObservedUtc >= now.AddHours(-1) && r.Previous == null && r.Current == null &&
                    (m.Type == MonitorType.CpuUsage || m.Type == MonitorType.MemoryUsage || m.Type == MonitorType.DiskUsage) &&
                    assigned.Any(t => t.DeviceId == r.DeviceId && t.MonitorId == r.MonitorId)
                group r by new { r.DeviceId, m.Type } into g
                select new { g.Key.DeviceId, g.Key.Type, Value = g.OrderByDescending(r => r.ObservedUtc).First().Average })
                .ToListAsync(ct);
            foreach (var row in rows)
                foreach (var metric in latest.Where(r => r.DeviceId == row.Id)) row.Metrics[metric.Type] = metric.Value;
        }
        var highest = new Dictionary<DashboardCard, List<DashboardUsage>>();
        if (cards != null)
        {
            foreach (var (card, type) in new[] { (DashboardCard.Cpu, MonitorType.CpuUsage),
                         (DashboardCard.Memory, MonitorType.MemoryUsage), (DashboardCard.Disk, MonitorType.DiskUsage) })
            {
                if (!Show(card)) continue;
                // Limit by the most recent summary per assigned device, never by historical peaks or alert transitions.
                var assigned = AlertLifecycle.Targets(db);
                var readings = from r in db.Set<MonitorReading>()
                    join m in db.Set<MonitorDefinition>() on new { Id = r.MonitorId, r.Revision } equals new { m.Id, m.Revision }
                    where m.Type == type && r.ObservedUtc >= now.AddHours(-1) && r.Previous == null && r.Current == null &&
                        assigned.Any(t => t.DeviceId == r.DeviceId && t.MonitorId == r.MonitorId)
                    select r;
                highest[card] = await (from d in DeviceGroupMembershipQuery.AllDevices(db)
                    from r in readings.Where(r => r.DeviceId == d.Id).OrderByDescending(r => r.ObservedUtc).ThenByDescending(r => r.ReportId).Take(1)
                    orderby r.Average descending, d.Name, d.Id
                    select new DashboardUsage(d.Id, d.Name, r.Average)).Take(5).ToListAsync(ct);
            }
        }
        var security = new Dictionary<DashboardCard, List<MonitorIncident>>();
        if (cards != null)
            foreach (var card in cards.Where(DashboardLayout.Security))
                security[card] = await SecurityFilter(db, card == DashboardCard.SecurityHistory ? incidents : open, card)
                    .OrderByDescending(a => a.ChangedUtc).Take(5).ToListAsync(ct);
        List<MonitorIncident> active = Show(DashboardCard.Active) ? await open.OrderByDescending(a => a.Severity).ThenByDescending(a => a.ChangedUtc).Take(5).ToListAsync(ct) : [];
        List<MonitorIncident> recovered = Show(DashboardCard.Recoveries) ? await incidents.Where(a => a.ClosedUtc != null && !a.Retired)
            .OrderByDescending(a => a.ClosedUtc).Take(5).ToListAsync(ct) : [];
        if (active.Count > 0) await AddImpactAsync(db, active, links: links, blocked: blocked, ct: ct);
        return ServiceResult<MonitoringOverview>.Ok(new(counts, rows, total, active, recovered, canView, now) { Network = network, Highest = highest, Security = security });
    }, logger);

    public Task<ServiceResult<DeviceMonitoring>> DeviceMonitoringAsync(int deviceId, int hours, CancellationToken ct,
        DeviceMonitoringSection section = DeviceMonitoringSection.All) =>
        ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync() || !await access.AllowedAsync(Constants.Permissions.DeviceView))
            return ServiceResult<DeviceMonitoring>.Fail(Forbidden);
        var seconds = hours switch { 1 => 60, 6 => 120, 24 => 300, 168 => 1800, 720 => 7200, _ => 0 };
        if (seconds == 0) return ServiceResult<DeviceMonitoring>.Fail("Monitoring.Invalid");
        await using var db = await factory.CreateContextAsync();
        var os = await db.Devices.Where(d => d.Id == deviceId && d.ArchivedAtUtc == null)
            .Select(d => d.AgentPlatform).SingleOrDefaultAsync(ct);
        if (os == null) return ServiceResult<DeviceMonitoring>.Fail("Common.NotFound", deviceId);
        var end = DateTime.UtcNow;
        var start = end.AddHours(-hours);
        var data = new DeviceMonitoring(start, end, [], [], [], [], []);
        var incidents = db.Set<MonitorIncident>().AsNoTracking().Where(a => a.DeviceId == deviceId);
        var open = incidents.Where(a => a.ClosedUtc == null).OrderByDescending(a => a.Severity);
        if (section is DeviceMonitoringSection.Alerts or DeviceMonitoringSection.All)
        {
            var active = await open.ToListAsync(ct);
            data = data with
            {
                Active = active,
                CheckAlerts = active.Select(a => new DeviceCheckAlert(a.MonitorId, a.Severity)).ToList(),
                Recent = await incidents.Where(a => a.ClosedUtc >= start).OrderByDescending(a => a.ClosedUtc).Take(10).ToListAsync(ct)
            };
            if (section == DeviceMonitoringSection.Alerts) return ServiceResult<DeviceMonitoring>.Ok(data);
        }

        var targets = AlertLifecycle.Targets(db).Where(t => t.DeviceId == deviceId);
        var compatible = MonitorCatalog.Entries.Where(x => x.Platforms.Contains(os)).Select(x => x.Type).ToArray();
        var definitions = db.Set<MonitorDefinition>().ForPlatforms(PolicyPlatformRules.Parse(os)).AsNoTracking().Where(m => compatible.Contains(m.Type));
        if (section is DeviceMonitoringSection.Checks or DeviceMonitoringSection.All)
        {
            var assigned = await definitions.Where(m => targets.Any(t => t.MonitorId == m.Id)).OrderBy(m => m.Name).ToListAsync(ct);
            var ids = assigned.Select(m => m.Id).ToArray();
            var performance = assigned.Where(m => m.Reporting == MonitorReporting.AlertsAndHistory &&
                m.ReadSettings() is PerformanceSettings).ToDictionary(m => m.Id);
            if (performance.Count != 0)
            {
                var tracked = performance.Keys.ToArray();
                var latest = await db.Set<MonitorReading>().Where(r => r.DeviceId == deviceId && tracked.Contains(r.MonitorId)
                    && r.Previous == null && r.Current == null)
                    .GroupBy(r => r.MonitorId).Select(g => g.OrderByDescending(r => r.ObservedUtc).First()).ToListAsync(ct);
                foreach (var reading in latest)
                {
                    var monitor = performance[reading.MonitorId];
                    if (reading.Revision == monitor.Revision &&
                        reading.ObservedUtc >= end.AddSeconds(-120 * monitor.HistoryMinutes - monitor.SampleSeconds))
                        data.ThresholdExceeded[monitor.Id] = reading.Average >= ((PerformanceSettings)monitor.ReadSettings()).Thresholds().Warning;
                }
            }
            var memberships = DeviceGroupMembershipQuery.ForDevice(db, deviceId).Select(g => g.Id);
            var inherited = await (from p in db.Set<MonitoringProfile>()
                where p.DirectCheckId != null && ids.Contains(p.DirectCheckId.Value) && p.Enabled
                from g in p.Groups where memberships.Contains(g.Id)
                select new { Check = p.DirectCheckId!.Value, g.Name }).ToListAsync(ct);
            var links = await (from t in targets
                join p in db.Set<MonitoringProfile>() on t.ProfileId equals p.Id
                where ids.Contains(t.MonitorId) && (p.DirectCheckId == null || p.Devices.Any(d => d.Id == deviceId))
                select new { t.MonitorId, Name = p.DirectCheckId != null ? null : p.Name }).Distinct().ToListAsync(ct);
            var profiles = links.Select(x => x.Name).OfType<string>().Distinct().Order().ToList();
            data = data with
            {
                Profiles = profiles, Definitions = assigned,
                Sources = links.GroupBy(l => l.MonitorId).ToDictionary(g => g.Key, g => g.Select(l => (string?)l.Name).ToList()),
                Inherited = inherited.ToLookup(x => x.Check, x => x.Name)
            };
            if (section == DeviceMonitoringSection.Checks)
                return ServiceResult<DeviceMonitoring>.Ok(data with
                {
                    CheckAlerts = await open.Select(a => new DeviceCheckAlert(a.MonitorId, a.Severity)).ToListAsync(ct)
                });
        }

        // Never include transition values in a trend. Weight each summary by its sample count.
        var summaries = from r in db.Set<MonitorReading>()
                        join m in definitions on new { Id = r.MonitorId, r.Revision } equals new { m.Id, m.Revision }
                        where r.DeviceId == deviceId && r.ObservedUtc >= start && r.ObservedUtc <= end &&
                              r.Previous == null && r.Current == null
                        select r;
        var buckets = await summaries.GroupBy(r => new
            {
                r.MonitorId, Bucket = Math.Floor((r.ObservedUtc - start).TotalSeconds / seconds)
            }).Select(g => new
            {
                g.Key.MonitorId, At = g.Max(r => r.ObservedUtc), Samples = g.Sum(r => r.Count),
                Average = g.Sum(r => r.Average * r.Count) / g.Sum(r => r.Count),
                Min = g.Min(r => r.Minimum), Max = g.Max(r => r.Maximum)
            }).ToListAsync(ct);
        var sourceIds = buckets.Select(b => b.MonitorId).Distinct().ToArray();
        var sources = await definitions.Where(m => sourceIds.Contains(m.Id) ||
                targets.Any(t => t.MonitorId == m.Id) && m.Reporting == MonitorReporting.AlertsAndHistory)
            .OrderBy(m => m.Type).ThenBy(m => m.Name).ToListAsync(ct);
        var points = buckets.ToLookup(b => b.MonitorId);
        var series = sources.Select(m => new MonitorSeries(m.Id, m.Name, m.Type, Math.Max(seconds, m.HistoryMinutes * 60),
            points[m.Id].OrderBy(b => b.At).Select(b => new MetricPoint(b.At, b.Average, b.Min, b.Max, b.Samples)).ToList(),
            m.ReadSettings() is LoadAverageSettings load ? load.Unit() : null)).ToList();
        return ServiceResult<DeviceMonitoring>.Ok(data with { Charts = series });
    }, logger);
}
