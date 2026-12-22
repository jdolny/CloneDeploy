using System.Text.Json;
using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal sealed partial class NetworkScheduler
{
    private sealed class Poll
    {
        public PortWatch Watch { get; init; } = null!;
        public MonitorDefinition Monitor { get; init; } = null!;
        public NetworkTarget Target { get; init; } = null!;
    }

    private static IQueryable<Poll> Eligible(CloneDeployDbContext db, DateTime now) =>
        from w in db.Set<PortWatch>()
        join n in db.Set<NetworkTarget>() on w.TargetId equals n.Id
        join s in db.Set<NetworkCheckState>() on n.Id equals s.TargetId
        join m in db.Set<MonitorDefinition>() on s.MonitorId equals m.Id
        where w.Enabled && n.Enabled && n.SnmpCredentialId != null && n.Address == w.Address && n.SnmpPort == w.SnmpPort &&
            s.Healthy == true && s.CheckedUtc >= now.AddSeconds(-2 * m.SampleSeconds - 30) &&
            n.CheckRevision == s.TargetRevision && m.Revision == s.MonitorRevision && m.Type == MonitorType.SnmpSystem &&
            n.Profiles.Any(p => p.Network && p.Enabled && (p.DirectCheckId != null || !n.ExcludedChecks.Contains(m.Id)) && p.Monitors.Any(d => d.Id == m.Id))
        select new Poll { Watch = w, Monitor = m, Target = n };

    private static async Task ClaimPortsAsync(CloneDeployDbContext db, List<NetworkJob> jobs, int capacity, Dictionary<int, int> probeSlots,
        Dictionary<int, Guid> ready, int[] blocked, int[] initial, int[] waiting, DateTime now, CancellationToken ct)
    {
        var local = ready.Keys.ToArray();
        var due = await Eligible(db, now).Where(p => p.Watch.NextUtc <= now &&
            !blocked.Contains(p.Target.Id) && !initial.Contains(p.Target.Id) &&
            (!waiting.Contains(p.Target.Id) || p.Watch.NextUtc < now.AddSeconds(-45)) &&
            (p.Target.ProbeId == null || local.Contains(p.Target.ProbeId.Value)))
            .OrderBy(p => p.Watch.NextUtc).ThenBy(p => p.Monitor.Id).Take(256).ToListAsync(ct);
        foreach (var item in due)
        {
            if (jobs.Count >= capacity) break;
            var w = item.Watch;
            var probe = item.Target.ProbeId;
            if (w.NextUtc > now || probe.HasValue && probeSlots.GetValueOrDefault(probe.Value) >= 4) continue;
            if (probe is int owner) probeSlots[owner] = probeSlots.GetValueOrDefault(owner) + 1;
            w.Lease = Guid.NewGuid();
            w.NextUtc = now.AddSeconds(45);
            jobs.Add(new(w.TargetId, item.Monitor.Id, w.Lease, probe, probe.HasValue ? ready[probe.Value] : Guid.Empty,
                w.Address, item.Monitor, w.Id));
        }
    }

    private async Task ExecutePortAsync(NetworkJob job, CancellationToken ct)
    {
        if (protector == null) return;
        var start = clock.GetUtcNow();
        var settings = (NetworkSettings)job.Definition!.ReadSettings();
        NetworkRequest request;
        Guid revision;
        await using (var context = await factory.CreateContextAsync())
        {
            var item = await (from p in Eligible(context, start.UtcDateTime)
                join c in context.ManagedCredentials.IgnoreQueryFilters() on p.Target.SnmpCredentialId equals c.Id
                where p.Watch.Id == job.WatchId && p.Watch.Lease == job.Lease && p.Target.Id == job.TargetId &&
                    p.Target.ProbeId == job.ProbeId && p.Target.Address == job.Host && p.Monitor.Id == job.MonitorId &&
                    p.Monitor.Revision == job.Definition.Revision && c.Kind != CredentialKind.Password
                select new { p.Watch, p.Target.CheckRevision, Credential = c }).SingleOrDefaultAsync(ct);
            if (item == null) return;
            revision = item.CheckRevision;
            var options = JsonSerializer.Deserialize<PortOptions>(item.Watch.SettingsJson)!;
            settings.Port = item.Watch.SnmpPort;
            var access = ManagedCredentialAdministration.ReadSnmp(item.Credential, protector);
            request = new(Guid.NewGuid(), job.DeviceGuid, start.AddSeconds(settings.TimeoutSeconds + 4), job.Host,
                MonitorType.SnmpSystem, settings, access, Port: new(item.Watch.Index, options.Bandwidth, options.Errors));
        }
        var reply = await source.RunAsync(job.ProbeId, request, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        await using var db = await factory.CreateContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AlertLifecycle.LockAsync(db, -job.TargetId, ct);
        var w = await db.Set<PortWatch>().Include(w => w.Target).Include(w => w.Rules)
            .SingleOrDefaultAsync(w => w.Id == job.WatchId && w.Lease == job.Lease && w.Enabled &&
                w.Target.CheckRevision == revision && w.Target.Enabled && w.Target.Profiles.Any(p => p.Enabled && p.Network &&
                    (p.DirectCheckId != null || !w.Target.ExcludedChecks.Contains(job.MonitorId)) && p.Monitors.Any(m => m.Id == job.MonitorId && m.Revision == job.Definition.Revision)), ct);
        if (w == null) return;
        w.Lease = Guid.Empty;
        w.NextUtc = start.UtcDateTime.AddSeconds(w.IntervalSeconds);
        var reading = reply?.Outcome == NetworkOutcome.Available && reply.Valid(request.Id) ? reply.Reading : null;
        if (reading == null || reading.Index != w.Index || (reading.Name ?? $"#{reading.Index}") != w.Name ||
            reading.Type != w.InterfaceType || (await NetworkDependencies.ReadAsync(db, now, ct)).Blocked.Contains(-w.TargetId) ||
            await NetworkAssignments.Unavailable(db, now).ContainsAsync(-w.TargetId, ct))
        {
            w.ReadingJson = null;
            w.InBps = w.OutBps = null;
            foreach (var rule in w.Rules) rule.SinceUtc = rule.CriticalSinceUtc = null;
        }
        else
        {
            w.AwaitingRecheck = false;
            await RecordAsync(db, w, reading, now, ct);
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private static async Task RecordAsync(CloneDeployDbContext db, PortWatch watch, PortReading reading,
        DateTime now, CancellationToken ct)
    {
        var settings = JsonSerializer.Deserialize<PortOptions>(watch.SettingsJson)!;
        var prior = watch.ReadingJson == null ? null : JsonSerializer.Deserialize<PortReading>(watch.ReadingJson);
        var elapsed = (now - (watch.ObservedUtc ?? now)).TotalSeconds;
        var metrics = PortMetrics.Evaluate(settings, prior, reading, elapsed);
        watch.ObservedUtc = now;
        watch.ReadingJson = JsonSerializer.Serialize(reading);
        watch.InBps = settings.Bandwidth ? metrics.InBps : null;
        watch.OutBps = settings.Bandwidth ? metrics.OutBps : null;
        if (settings.History && watch.InBps is double inbound && watch.OutBps is double outbound)
            db.Add(new PortSample { WatchId = watch.Id, AtUtc = now, InBps = inbound, OutBps = outbound });
        if (watch.Rules.Count == 0) return;
        var ids = watch.Rules.Select(r => -r.Id).ToArray();
        var open = await db.Set<MonitorIncident>().Where(a => a.DeviceId == -watch.TargetId && ids.Contains(a.MonitorId) &&
            a.ClosedUtc == null && a.Revision == watch.Revision).ToDictionaryAsync(a => a.MonitorId, ct);
        foreach (var rule in watch.Rules)
        {
            var (failed, critical, detail) = metrics.Condition(rule.Condition, reading, settings);
            if (failed != true || elapsed > watch.IntervalSeconds * 2 + 15 || prior == null)
                rule.SinceUtc = rule.CriticalSinceUtc = null;
            if (failed == null) continue;
            MonitorSeverity? level = null;
            if (failed.Value)
            {
                rule.SinceUtc ??= now;
                rule.CriticalSinceUtc = critical ? rule.CriticalSinceUtc ?? now : null;
                var cutoff = now.AddSeconds(-settings.DurationSeconds);
                if (rule.SinceUtc > cutoff) continue;
                level = rule.CriticalSinceUtc <= cutoff ? MonitorSeverity.Critical : MonitorSeverity.Warning;
            }
            var existing = open.GetValueOrDefault(-rule.Id);
            if (level == null ? existing == null : existing != null && existing.Severity >= level) continue;
            await AlertLifecycle.ApplyAsync(db, -watch.TargetId, watch.Target.Name, -rule.Id, settings.AlertName(watch.Name, rule.Condition),
                watch.Revision, now, level, rule.Condition == PortCondition.Utilization ? metrics.Percent : null, ct, detail);
        }
    }
}
