using System.Security.Claims;
using System.Text.Json;
using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed record PortSelection(int Index, string Name, int Type, Guid Revision)
{
    public static string Identity(SnmpInterface row) => row.Name ?? row.Description ?? $"#{row.Index}";
}
public sealed record PortView(int TargetId, string Target, PortSelection Port, PortOptions Options,
    DateTime? ObservedUtc, double? InBps, double? OutBps, PortReading? Reading)
{
    internal int WatchId { get; init; }
    public string DisplayName => Options.DisplayName(Port.Name);
    public double? Utilization => PortMetrics.Utilization(Options, Reading?.SpeedBps, InBps, OutBps);
}
public sealed record TrafficPoint(DateTime AtUtc, double InBps, double OutBps, double PeakIn, double PeakOut, int Samples = 1);
public sealed record TrafficHistory(DateTime Start, DateTime End, int Seconds, List<TrafficPoint> Points);

public sealed partial class MonitoringAdministration
{
    public Task<ServiceResult<List<PortView>>> PortsAsync(int? targetId = null, bool bandwidthOnly = false) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<List<PortView>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var now = DateTime.UtcNow;
        var watches = db.Set<PortWatch>().AsNoTracking().Where(w => w.Address == w.Target.Address && w.SnmpPort == w.Target.SnmpPort);
        if (targetId.HasValue) watches = watches.Where(w => w.TargetId == targetId);
        else watches = watches.Where(w => w.Enabled && w.Target.Enabled && w.Target.SnmpCredentialId != null &&
            w.Target.Profiles.Any(p => p.Enabled && p.Network && p.Monitors.Any(m => m.Type == MonitorType.SnmpSystem)));
        var rows = await watches.OrderBy(w => w.Target.Name).ThenBy(w => w.Index)
            .Select(w => new { Watch = w, Target = w.Target.Name }).ToListAsync();
        if (rows.Count == 0) return ServiceResult<List<PortView>>.Ok([]);
        var blocked = (await NetworkDependencies.ReadAsync(db, now, default)).Blocked;
        blocked.UnionWith(await NetworkAssignments.Unavailable(db, now).ToListAsync());
        var result = new List<PortView>();
        foreach (var row in rows)
        {
            var w = row.Watch;
            var options = JsonSerializer.Deserialize<PortOptions>(w.SettingsJson)!;
            if ((!targetId.HasValue || bandwidthOnly) && (!w.Enabled || !options.Bandwidth)) continue;
            var current = w.Enabled && w.ReadingJson != null && !blocked.Contains(-w.TargetId) &&
                w.ObservedUtc >= now.AddSeconds(-2 * w.IntervalSeconds - 15);
            result.Add(new(w.TargetId, row.Target, new(w.Index, w.Name, w.InterfaceType, w.Revision), options,
                w.ObservedUtc, current ? w.InBps : null, current ? w.OutBps : null,
                current ? JsonSerializer.Deserialize<PortReading>(w.ReadingJson!) : null) { WatchId = w.Id });
        }
        return ServiceResult<List<PortView>>.Ok(result);
    }, logger);

    public Task<ServiceResult> SavePortsAsync(int id, Guid revision, List<PortSelection> selected, PortOptions input) =>
        ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        if (selected.Count is 0 or > SnmpInterfaces.MaxRows || selected.DistinctBy(x => x.Index).Count() != selected.Count)
            return ServiceResult.Fail("Monitoring.InvalidPort");
        var inventory = await InterfacesAsync(id);
        if (!inventory.HasData || inventory.Data.Snapshot == null) return ServiceResult.Fail(Conflict);
        var rows = inventory.Data.Snapshot.Rows.ToDictionary(x => x.Index);
        await using var db = await factory.CreateContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await AlertLifecycle.LockAsync(db, -id, default);
        var target = await db.Set<NetworkTarget>().SingleOrDefaultAsync(t => t.Id == id && t.Revision == revision);
        if (target?.SnmpCredentialId == null) return ServiceResult.Fail(Conflict);
        var indexes = selected.Select(x => x.Index).ToArray();
        var existing = await db.Set<PortWatch>().Include(w => w.Rules)
            .Where(w => w.TargetId == id && w.Address == target.Address && w.SnmpPort == target.SnmpPort && indexes.Contains(w.Index))
            .ToListAsync();
        var retired = new List<int>();
        foreach (var selection in selected)
        {
            if (!rows.TryGetValue(selection.Index, out var row) || selection.Name != PortSelection.Identity(row) ||
                selection.Type != row.Type) return ServiceResult.Fail(Conflict);
            var matches = existing.Where(w => w.Index == row.Index).ToArray();
            var watch = matches.SingleOrDefault(w => w.Name == selection.Name && w.InterfaceType == selection.Type);
            if ((watch?.Revision ?? Guid.Empty) != selection.Revision) return ServiceResult.Fail(Conflict);
            var options = input with
            {
                Label = input.Bandwidth && !string.IsNullOrWhiteSpace(input.Label) ? input.Label.Trim() : null,
                ExpectedSpeed = input.Speed ? input.ExpectedSpeed ?? row.SpeedBps : null
            };
            if (!options.Valid()) return ServiceResult.Fail("Monitoring.InvalidPort");
            foreach (var old in matches.Where(w => w != watch && w.Enabled))
            {
                old.Enabled = false;
                old.Lease = Guid.Empty;
                old.Revision = Guid.NewGuid();
                retired.AddRange(old.Rules.Select(r => -r.Id));
            }
            if (watch == null)
            {
                if (!options.Enabled) continue;
                watch = new PortWatch { TargetId = id, Address = target.Address, SnmpPort = target.SnmpPort,
                    Index = row.Index, Name = selection.Name, InterfaceType = row.Type };
                db.Add(watch);
            }
            else if (watch.Enabled == options.Enabled &&
                     JsonSerializer.Deserialize<PortOptions>(watch.SettingsJson) is { } previous &&
                     (previous with { Label = options.Label }) == options)
            {
                if (previous.Label == options.Label) continue;
                // A display-only edit must not reset counters, threshold timers or open incidents.
                var revisionBefore = watch.Revision;
                watch.Revision = Guid.NewGuid();
                watch.SettingsJson = JsonSerializer.Serialize(options);
                var conditions = watch.Rules.ToDictionary(r => -r.Id, r => r.Condition);
                var ids = conditions.Keys.ToArray();
                var open = await db.Set<MonitorIncident>().Where(a => a.DeviceId == -id && a.ClosedUtc == null &&
                    a.Revision == revisionBefore && ids.Contains(a.MonitorId)).ToListAsync();
                foreach (var incident in open)
                {
                    incident.Revision = watch.Revision;
                    incident.MonitorName = options.AlertName(watch.Name, conditions[incident.MonitorId]);
                }
                continue;
            }
            retired.AddRange(watch.Rules.Select(r => -r.Id));
            watch.Revision = Guid.NewGuid();
            watch.Lease = Guid.Empty;
            watch.NextUtc = DateTime.UtcNow;
            watch.Enabled = options.Enabled;
            watch.IntervalSeconds = options.IntervalSeconds;
            watch.SettingsJson = JsonSerializer.Serialize(options);
            watch.ObservedUtc = null;
            watch.ReadingJson = null;
            watch.InBps = watch.OutBps = null;
            foreach (var rule in watch.Rules.ToArray())
            {
                if (!options.Has(rule.Condition)) db.Remove(rule);
                else rule.SinceUtc = rule.CriticalSinceUtc = null;
            }
            foreach (var kind in System.Enum.GetValues<PortCondition>())
                if (options.Has(kind) && watch.Rules.All(r => r.Condition != kind)) watch.Rules.Add(new() { Condition = kind });
        }
        var alerts = await db.Set<MonitorIncident>().Where(a => a.DeviceId == -id && a.ClosedUtc == null &&
            retired.Contains(a.MonitorId)).ToListAsync();
        foreach (var alert in alerts) await AlertLifecycle.RetireAsync(db, alert, DateTime.UtcNow, default);
        var user = await access.CurrentUserAsync();
        db.AuditLogs.Add(new AuditLog { AppUserId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!),
            UserName = user.Identity?.Name ?? "", ObjectType = nameof(PortWatch), ObjectId = id,
            ObjectName = target.Name, AuditType = AuditType.Update, ObjectJson = JsonSerializer.Serialize(new { indexes, input }) });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Ok();
    }, logger, mapError: MapError);

    // Aggregate all recorded interfaces in one query. Preserve sample counts for the whole-range averages.
    public Task<ServiceResult<Dictionary<int, TrafficHistory>>> BandwidthHistoryAsync(int targetId,
        IReadOnlyList<PortView> ports, int hours, CancellationToken ct) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<Dictionary<int, TrafficHistory>>.Fail(Forbidden);
        if (hours is not (1 or 6 or 24 or 168 or 720)) return ServiceResult<Dictionary<int, TrafficHistory>>.Fail("Monitoring.Invalid");
        var end = DateTime.UtcNow;
        var start = end.AddHours(-hours);
        var recorded = ports.Where(p => p.TargetId == targetId && p.Options.Bandwidth && p.Options.History).ToArray();
        var history = recorded.ToDictionary(p => p.WatchId, p => new TrafficHistory(start, end, Math.Max(p.Options.IntervalSeconds, hours * 10), []));
        if (history.Count == 0) return ServiceResult<Dictionary<int, TrafficHistory>>.Ok(history);
        var ids = history.Keys.ToArray();
        var width = hours * 10;
        await using var db = await factory.CreateContextAsync();
        var samples = from w in db.Set<PortWatch>()
                      join p in db.Set<PortSample>() on w.Id equals p.WatchId
                      where w.TargetId == targetId && ids.Contains(w.Id) && w.Enabled &&
                            w.Address == w.Target.Address && w.SnmpPort == w.Target.SnmpPort &&
                            p.AtUtc >= start && p.AtUtc <= end
                      group p by new { p.WatchId, Bucket = Math.Floor((p.AtUtc - start).TotalSeconds / Math.Max(w.IntervalSeconds, width)) }
                      into g
                      select new { g.Key.WatchId, At = g.Max(x => x.AtUtc), In = g.Average(x => x.InBps),
                          Out = g.Average(x => x.OutBps), PeakIn = g.Max(x => x.InBps), PeakOut = g.Max(x => x.OutBps), Count = g.Count() };
        foreach (var p in await samples.OrderBy(p => p.At).ToListAsync(ct))
            history[p.WatchId].Points.Add(new(p.At, p.In, p.Out, p.PeakIn, p.PeakOut, p.Count));
        return ServiceResult<Dictionary<int, TrafficHistory>>.Ok(history);
    }, logger);
}
