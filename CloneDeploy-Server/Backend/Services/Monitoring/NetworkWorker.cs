using CloneDeploy_Agent.Contracts;
using CloneDeploy_Agent.Monitoring;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal interface INetworkSource
{
    Task<NetworkReply?> RunAsync(int? probeId, NetworkRequest request, CancellationToken ct);
}

internal sealed class NetworkSource(AgentConnectionService connections, AgentServerInstance instance,
    IHubContext<AgentHub> hub) : INetworkSource
{
    public async Task<NetworkReply?> RunAsync(int? probeId, NetworkRequest request, CancellationToken ct)
    {
        if (probeId == null) return await NetworkRunner.RunAsync(request, ct);
        var socket = await connections.FindActiveAsync(probeId.Value, ct);
        if (socket == null || socket.ServerInstanceId != instance.Id) return null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds((request.Settings?.TimeoutSeconds ?? 2) + 3));
        try
        {
            var reply = await hub.Clients.Client(socket.ConnectionId)
                .InvokeAsync<NetworkReply>(AgentHubProtocol.NetworkCheck, request, timeout.Token);
            return reply != null && reply.Valid(request.Id) ? reply : null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HubException or IOException or OperationCanceledException)
        { return null; }
    }
}

internal sealed class NetworkWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<NetworkWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5), clock);
        var running = new List<Task>();
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                try
                {
                    running.RemoveAll(t => t.IsCompleted);
                    await using var scope = scopes.CreateAsyncScope();
                    var scheduler = scope.ServiceProvider.GetRequiredService<NetworkScheduler>();
                    foreach (var job in await scheduler.ClaimAsync(24 - running.Count, ct))
                        running.Add(ExecuteJobAsync(job, ct));
                }
                catch (Exception ex) when (!ct.IsCancellationRequested) { logger.LogError(ex, "Network scheduling failed"); }
            }
        }
        finally { await Task.WhenAll(running); }
    }

    private async Task ExecuteJobAsync(NetworkJob job, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<NetworkScheduler>().ExecuteAsync(job, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) { logger.LogWarning(ex, "Network check failed for {Target} / {Monitor}", job.TargetId, job.MonitorId); }
    }
}

internal sealed record NetworkJob(int TargetId, int MonitorId, Guid Lease, int? ProbeId, Guid DeviceGuid,
    string Host, MonitorDefinition? Definition, int? WatchId = null);

internal sealed partial class NetworkScheduler(ICloneDeployDbFactory factory, AgentServerInstance instance,
    TimeProvider clock, INetworkSource source, ISecretProtector? protector = null)
{
    // Claim work in a short transaction. Never hold a database connection across a network check.
    internal async Task<List<NetworkJob>> ClaimAsync(int capacity, CancellationToken ct)
    {
        var jobs = new List<NetworkJob>();
        if (capacity <= 0) return jobs;
        await using var db = await factory.CreateContextAsync();
        if (!await db.Set<NetworkTarget>().AnyAsync(n => n.Enabled, ct)) return jobs;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock(68335, 0) AS \"Value\"").SingleAsync(ct))
            return jobs;
        var now = clock.GetUtcNow().UtcDateTime;
        var devices = NetworkAssignments.Probes(db).Select(x => x.DeviceId);
        var probes = await db.Set<NetworkProbe>().Where(p => devices.Contains(p.DeviceId))
            .Include(p => p.Device).ToArrayAsync(ct);
        // Rotate the limited heartbeat slots even if some connected agents never respond.
        Random.Shared.Shuffle(probes);
        var active = AgentConnectionService.ActiveCertificates(db, now);
        var cutoff = now - AgentConnectionService.PresenceLifetime;
        var sockets = await db.SocketConnections.Where(s => devices.Contains(s.DeviceId) && s.LastSeenAtUtc > cutoff &&
            active.Any(c => c.Id == s.AgentCertificateId && c.DeviceId == s.DeviceId))
            .ToDictionaryAsync(s => s.DeviceId, s => s.ServerInstanceId, ct);
        var offline = await db.Set<MonitorIncident>().Where(a => a.MonitorId == 0 && a.ClosedUtc == null)
            .Select(a => a.DeviceId).ToHashSetAsync(ct);
        var ready = new Dictionary<int, Guid>();
        foreach (var probe in probes)
        {
            if (sockets.TryGetValue(probe.DeviceId, out var owner) && owner != instance.Id) continue;
            if (owner == Guid.Empty && probe.MissingSinceUtc != null &&
                (probe.MissingSinceUtc > cutoff || offline.Contains(probe.DeviceId))) continue;
            if (owner == instance.Id && probe.MissingSinceUtc == null && probe.ConfirmedUtc > cutoff)
                ready[probe.DeviceId] = probe.Device.Guid;
            if (owner == Guid.Empty || probe.ConfirmedUtc == null || probe.ConfirmedUtc <= now.AddSeconds(-30) ||
                probe.MissingSinceUtc != null)
            {
                if (jobs.Count < Math.Max(1, capacity / 2))
                    jobs.Add(new(0, 0, probe.Revision, probe.DeviceId, probe.Device.Guid, "", null));
            }
        }

        var assignments = NetworkAssignments.Targets(db);
        var keys = assignments.Select(a => new { TargetId = -a.DeviceId, a.MonitorId }).Distinct();
        var states = db.Set<NetworkCheckState>();
        await states.Where(s => !assignments.Any(a => a.DeviceId == -s.TargetId && a.MonitorId == s.MonitorId))
            .ExecuteDeleteAsync(ct);

        var changed = await (from k in keys
                             join n in db.Set<NetworkTarget>() on k.TargetId equals n.Id
                             join m in db.Set<MonitorDefinition>() on k.MonitorId equals m.Id
                             where !states.Any(s => s.TargetId == n.Id && s.MonitorId == m.Id &&
                                 s.TargetRevision == n.CheckRevision && s.MonitorRevision == m.Revision)
                             select new { k.TargetId, k.MonitorId, Target = n.CheckRevision, Monitor = m.Revision, m.SampleSeconds })
            .Take(500).ToListAsync(ct);
        if (changed.Count > 0)
        {
            var ids = changed.Select(c => c.TargetId).Distinct().ToArray();
            var existing = await states.Where(s => ids.Contains(s.TargetId)).ToDictionaryAsync(s => (s.TargetId, s.MonitorId), ct);
            foreach (var pair in changed)
            {
                if (!existing.TryGetValue((pair.TargetId, pair.MonitorId), out var state))
                {
                    state = new() { TargetId = pair.TargetId, MonitorId = pair.MonitorId };
                    db.Add(state);
                }
                state.TargetRevision = pair.Target;
                state.MonitorRevision = pair.Monitor;
                state.Lease = Guid.Empty;
                state.Healthy = null;
                state.Detail = null;
                state.HardwareJson = null;
                state.SnmpSystemJson = null;
                state.SnmpCollectedUtc = null;
                state.CheckedUtc = state.SinceUtc = null;
                state.Milliseconds = null;
                state.NextUtc = now.AddSeconds(Random.Shared.NextDouble() * Math.Min(pair.SampleSeconds, 30));
            }
            await db.SaveChangesAsync(ct);
        }
        var dependencies = await NetworkDependencies.ReadAsync(db, now, ct);
        var blocked = dependencies.Blocked.Where(id => id < 0).Select(id => -id).ToArray();
        if (blocked.Length > 0)
        {
            // Invalidate outstanding leases and require a fresh result after the path recovers.
            await states.Where(s => blocked.Contains(s.TargetId) && (s.CheckedUtc != null || s.Lease != Guid.Empty))
                .ExecuteUpdateAsync(update => update.SetProperty(s => s.Lease, Guid.Empty)
                    .SetProperty(s => s.CheckedUtc, (DateTime?)null).SetProperty(s => s.SinceUtc, (DateTime?)null)
                    .SetProperty(s => s.Healthy, (bool?)null).SetProperty(s => s.NextUtc, now), ct);
        }
        var waiting = dependencies.Waiting.Where(id => id < 0).Select(id => -id).ToArray();
        var initial = dependencies.Initial.Where(id => id < 0).Select(id => -id).ToArray();
        // Bound scheduling delays for deep hierarchies and fast polling intervals.
        var overdue = now.AddSeconds(-45);
        var local = ready.Keys.ToArray();
        var due = await (from s in states
                         join n in db.Set<NetworkTarget>() on s.TargetId equals n.Id
                         join m in db.Set<MonitorDefinition>() on s.MonitorId equals m.Id
                         where s.NextUtc <= now && !blocked.Contains(n.Id) && n.Enabled &&
                             !initial.Contains(n.Id) && (!waiting.Contains(n.Id) || s.NextUtc < overdue) &&
                             n.CheckRevision == s.TargetRevision && m.Revision == s.MonitorRevision &&
                             (n.ProbeId == null || local.Contains(n.ProbeId.Value))
                         orderby s.NextUtc
                         select new { State = s, n.Address, n.ProbeId, Monitor = m }).Take(256).ToListAsync(ct);
        foreach (var item in due)
        {
            if (jobs.Count >= capacity) break;
            if (item.ProbeId != null && jobs.Count(j => j.ProbeId == item.ProbeId && j.MonitorId > 0) >= 4) continue;
            var state = item.State;
            state.Lease = Guid.NewGuid();
            state.NextUtc = now.AddSeconds(45);
            jobs.Add(new(state.TargetId, state.MonitorId, state.Lease, item.ProbeId,
                item.ProbeId is int id ? ready[id] : Guid.Empty, item.Address, item.Monitor));
        }
        if (jobs.Count < capacity)
            await ClaimPortsAsync(db, jobs, capacity, ready, blocked, initial, waiting, now, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return jobs;
    }

    private sealed record Binding(SnmpAccess? Access, int? TemplateId, SnmpHardwarePlan? Plan);

    private async Task<Binding?> ResolveSnmpAsync(NetworkJob job, NetworkSettings settings, CancellationToken ct)
    {
        if (protector == null) return null;
        await using var db = await factory.CreateContextAsync();
        // Recheck the lease and credential destination immediately before dispatch.
        var row = await (from n in db.Set<NetworkTarget>()
            join s in db.Set<NetworkCheckState>() on n.Id equals s.TargetId
            join c in db.ManagedCredentials.IgnoreQueryFilters() on n.SnmpCredentialId equals c.Id
            where n.Enabled && n.Id == job.TargetId && n.ProbeId == job.ProbeId && n.Address == job.Host &&
                s.Lease == job.Lease && s.MonitorId == job.MonitorId && s.TargetRevision == n.CheckRevision &&
                c.Kind != CredentialKind.Password && n.Profiles.Any(p => p.Network && p.Enabled &&
                    p.Monitors.Any(m => m.Id == job.MonitorId && m.Revision == s.MonitorRevision && m.Type == job.Definition!.Type))
            select new { n.SnmpPort, n.SnmpTemplateId, Plan = n.SnmpTemplate!.PlanJson, Credential = c }).SingleOrDefaultAsync(ct);
        if (row == null) return null;
        settings.Port = row.SnmpPort;
        return new(ManagedCredentialAdministration.ReadSnmp(row.Credential, protector), row.SnmpTemplateId,
            row.Plan == null ? null : System.Text.Json.JsonSerializer.Deserialize<SnmpHardwarePlan>(row.Plan));
    }

    internal async Task ExecuteAsync(NetworkJob job, CancellationToken ct)
    {
        if (job.WatchId.HasValue) { await ExecutePortAsync(job, ct); return; }
        var settings = (NetworkSettings?)job.Definition?.ReadSettings();
        var system = job.Definition?.Type == MonitorType.SnmpSystem;
        var numeric = job.Definition?.Type == MonitorType.SnmpValue;
        var snmp = system || numeric;
        var binding = snmp ? await ResolveSnmpAsync(job, settings!, ct) : null;
        var start = clock.GetUtcNow();
        var request = new NetworkRequest(Guid.NewGuid(), job.DeviceGuid, start.AddSeconds((settings?.TimeoutSeconds ?? 2) + 4),
            job.Host, job.Definition?.Type ?? default, settings, binding?.Access, DiscoverInterfaces: system, Hardware: system ? binding?.Plan : null);
        var reply = snmp && binding?.Access?.Valid() != true ? new NetworkReply(request.Id, NetworkOutcome.SnmpNotConfigured, 0)
            : await source.RunAsync(job.ProbeId, request, ct);
        if (system && reply?.Outcome == NetworkOutcome.Available && reply.SystemInfo?.Valid() != true)
            reply = new NetworkReply(request.Id, NetworkOutcome.SnmpInvalid, 0);
        var payload = system && reply?.Outcome == NetworkOutcome.Available &&
            SnmpInterfaces.Unpack(reply.InterfacePayload) is { Rows.Length: > 0 } ? reply.InterfacePayload : null;
        var now = clock.GetUtcNow().UtcDateTime;
        await using var db = await factory.CreateContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AlertLifecycle.LockAsync(db, job.TargetId == 0 ? job.ProbeId!.Value : -job.TargetId, ct);
        if (job.TargetId == 0)
        {
            var probe = await db.Set<NetworkProbe>().Include(x => x.Device)
                .SingleOrDefaultAsync(p => p.DeviceId == job.ProbeId && p.Revision == job.Lease, ct);
            if (probe == null || !await NetworkAssignments.Probes(db).AnyAsync(p => p.DeviceId == probe.DeviceId, ct)) return;
            var online = reply?.Outcome == NetworkOutcome.Available;
            if (online)
            {
                probe.ConfirmedUtc = now;
                if (probe.MissingSinceUtc != null)
                {
                    probe.MissingSinceUtc = null;
                    await AlertLifecycle.ApplyAsync(db, probe.DeviceId, probe.Device.Name, 0, "Monitoring probe offline",
                        probe.Revision, now, null, null, ct);
                }
            }
            else
            {
                if (probe.MissingSinceUtc == null)
                {
                    probe.MissingSinceUtc = now;
                    var targets = db.Set<NetworkTarget>().Where(n => n.ProbeId == probe.DeviceId).Select(n => n.Id);
                    await db.Set<NetworkCheckState>().Where(s => targets.Contains(s.TargetId)).ExecuteUpdateAsync(set =>
                        set.SetProperty(s => s.Healthy, (bool?)null)
                            .SetProperty(s => s.Detail, (string?)null).SetProperty(s => s.Milliseconds, (double?)null).SetProperty(s => s.SinceUtc, (DateTime?)null)
                            .SetProperty(s => s.Lease, Guid.Empty).SetProperty(s => s.NextUtc, now), ct);
                }
                if (probe.MissingSinceUtc <= now.AddSeconds(-90) &&
                    !(await NetworkDependencies.ReadAsync(db, now, ct)).Blocked.Contains(probe.DeviceId))
                    await AlertLifecycle.ApplyAsync(db, probe.DeviceId, probe.Device.Name, 0, "Monitoring probe offline",
                        probe.Revision, now, MonitorSeverity.Critical, null, ct);
            }
        }
        else
        {
            var state = await db.Set<NetworkCheckState>().SingleOrDefaultAsync(x => x.TargetId == job.TargetId &&
                x.MonitorId == job.MonitorId && x.Lease == job.Lease, ct);
            if (state == null) return;
            var target = await db.Set<NetworkTarget>().SingleOrDefaultAsync(n => n.Id == job.TargetId &&
                n.Enabled && n.CheckRevision == state.TargetRevision && n.ProbeId == job.ProbeId && n.Profiles.Any(p =>
                    p.Enabled && p.Network && p.Monitors.Any(m => m.Id == job.MonitorId && m.Revision == state.MonitorRevision)), ct);
            if (target == null || binding != null && target.SnmpTemplateId != binding.TemplateId) return;
            var monitor = job.Definition!;
            state.NextUtc = start.UtcDateTime.AddSeconds(monitor.SampleSeconds);
            state.Lease = Guid.Empty;
            bool? success = reply == null || reply.Outcome is NetworkOutcome.Unavailable or NetworkOutcome.Blocked or NetworkOutcome.SnmpNotConfigured
                ? null : reply.Outcome == NetworkOutcome.Available;
            var metric = numeric ? settings!.Metric : null;
            var reading = success == true ? metric?.ConvertReading(reply!.RawValue, reply.Capacity) : null;
            // A missing OID has no threshold state. A separate availability check handles device outages.
            if (numeric) success = reading.HasValue ? !metric!.Triggered(reading.Value) : null;
            if (state.Healthy != success || state.CheckedUtc == null || state.CheckedUtc < now.AddSeconds(-2 * monitor.SampleSeconds))
                state.SinceUtc = now;
            if (system && success == true)
            {
                state.SnmpSystemJson = System.Text.Json.JsonSerializer.Serialize(reply!.SystemInfo);
                state.HardwareJson = binding?.Plan != null && reply.Hardware?.ForPlan(binding.Plan) is { } hardware
                    ? System.Text.Json.JsonSerializer.Serialize(hardware) : null;
                state.SnmpCollectedUtc = now;
                if (payload != null)
                {
                    var interfaces = db.Set<NetworkInterfaceSnapshot>();
                    var snapshot = await interfaces.FindAsync([target.Id, monitor.Id], ct);
                    if (snapshot == null)
                    {
                        snapshot = new() { TargetId = target.Id, MonitorId = monitor.Id };
                        interfaces.Add(snapshot);
                    }
                    snapshot.TargetRevision = target.CheckRevision;
                    snapshot.MonitorRevision = monitor.Revision;
                    snapshot.CollectedUtc = now;
                    snapshot.Payload = payload;
                }
            }
            state.Healthy = success;
            state.CheckedUtc = now;
            state.Milliseconds = success == true || reading != null ? reply!.Milliseconds : null;
            state.Detail = (reply?.Outcome ?? NetworkOutcome.Unavailable).ToString() +
                (reply?.Value is int value ? $" ({value})" : "");
            string? metricDetail = null;
            if (reading != null)
            {
                var status = success == true ? "MetricNormal" : "MetricTriggered";
                var formatted = $"{reading.Value:G10} {metric!.Unit.Trim()}".TrimEnd();
                state.Detail = $"{status} ({formatted})";
                metricDetail = success == true ? formatted :
                    $"{formatted} · {metric.Comparison} {metric.Threshold:G10} {metric.Unit}".TrimEnd();
            }
            else if (numeric && reply?.Outcome == NetworkOutcome.Available) state.Detail = "MetricMissing";
            if (settings!.TrackLatency && (numeric ? reading != null : success == true))
                db.Add(new NetworkSample { TargetId = target.Id, MonitorId = monitor.Id, TargetRevision = target.CheckRevision,
                    MonitorRevision = monitor.Revision, AtUtc = now, Milliseconds = reply!.Milliseconds, Reading = reading });
            if (success != null && state.SinceUtc <= now.AddSeconds(-(success.Value ? settings!.RecoverySeconds : settings!.DurationSeconds)))
            {
                // On the first failure, check upstream availability before opening a downstream incident.
                if (!success.Value && state.SinceUtc == now &&
                    await db.Set<NetworkDependency>().AnyAsync(l => l.TargetId == target.Id, ct))
                {
                    var parents = db.Set<NetworkDependency>().Where(l => l.TargetId == target.Id);
                    await db.Set<NetworkCheckState>().Where(s => s.Lease == Guid.Empty && s.NextUtc > now &&
                        parents.Any(p => p.ParentId == s.TargetId && p.MonitorId == s.MonitorId))
                        .ExecuteUpdateAsync(u => u.SetProperty(s => s.NextUtc, now), ct);
                    state.NextUtc = now;
                    await db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    return;
                }
                var open = await db.Set<MonitorIncident>().AnyAsync(a => a.DeviceId == -target.Id &&
                    a.MonitorId == monitor.Id && a.ClosedUtc == null && a.Revision == monitor.Revision, ct);
                if ((success.Value ? open : !open) &&
                    !(await NetworkDependencies.ReadAsync(db, now, ct)).Blocked.Contains(-target.Id))
                    await AlertLifecycle.ApplyAsync(db, -target.Id, target.Name, monitor.Id, monitor.Name, monitor.Revision,
                        now, success.Value ? null : settings.Severity, null, ct, metricDetail ?? state.Detail);
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
