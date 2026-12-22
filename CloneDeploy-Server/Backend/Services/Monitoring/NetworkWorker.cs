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
            // Older probes reject the empty host instead of resolving a custom query against their default DNS.
            var outbound = request is { Type: MonitorType.Dns, Settings.Dns: not null }
                ? request with { Host = "", DnsQueryName = request.Host }
                : request.Settings?.ExtendedRequest(request.Type) == true
                    ? request with { Host = "", ServiceHost = request.Host } : request;
            var reply = await hub.Clients.Client(socket.ConnectionId)
                .InvokeAsync<NetworkReply>(AgentHubProtocol.NetworkCheck, outbound, timeout.Token);
            if (outbound.DnsQueryName != null && reply?.Outcome == NetworkOutcome.Blocked) return null;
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
        var running = new List<(NetworkJob Job, Task Work)>();
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                try
                {
                    running.RemoveAll(t => t.Work.IsCompleted);
                    await using var scope = scopes.CreateAsyncScope();
                    var scheduler = scope.ServiceProvider.GetRequiredService<NetworkScheduler>();
                    var probes = running.Where(t => t.Job.ProbeId.HasValue && t.Job.MonitorId > 0)
                        .GroupBy(t => t.Job.ProbeId!.Value).ToDictionary(g => g.Key, g => g.Sum(t => t.Job.Slots));
                    foreach (var job in await scheduler.ClaimAsync(24 - running.Sum(t => t.Job.Slots), ct, probes))
                        running.Add((job, ExecuteJobAsync(job, ct)));
                }
                catch (Exception ex) when (!ct.IsCancellationRequested) { logger.LogError(ex, "Network scheduling failed"); }
            }
        }
        finally { await Task.WhenAll(running.Select(t => t.Work)); }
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
    string Host, MonitorDefinition? Definition, int? WatchId = null, int Slots = 1, int? CredentialId = null,
    bool Availability = false, bool ConfirmSnmp = false);

internal sealed partial class NetworkScheduler(ICloneDeployDbFactory factory, AgentServerInstance instance,
    TimeProvider clock, INetworkSource source, ISecretProtector? protector = null)
{
    // Claim work in a short transaction. Never hold a database connection across a network check.
    internal async Task<List<NetworkJob>> ClaimAsync(int capacity, CancellationToken ct, Dictionary<int, int>? probeSlots = null)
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
                state.DnsAnswers = state.DnsBaseline = null;
                state.ServiceInfoJson = state.FingerprintBaseline = null;
                state.PacketLoss = null;
                state.InternetJson = null;
                state.CertificateDaysRemaining = null;
                state.CertificateSubject = null;
                state.CertificateExpiresUtc = null;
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
        // Poll the availability check first when both it and a sibling are due.
        var gates = (await DeviceAvailability.GatesAsync(db, now, ct)).Where(g => g.Pending || g.Healthy == false).ToArray();
        var gated = gates.Select(g => g.TargetId).ToArray();
        var gateByTarget = gates.ToDictionary(g => g.TargetId);
        var gateIds = gates.Select(g => g.MonitorId).ToArray();
        var due = await (from s in states
                         join n in db.Set<NetworkTarget>() on s.TargetId equals n.Id
                         join m in db.Set<MonitorDefinition>() on s.MonitorId equals m.Id
                         where s.NextUtc <= now && !blocked.Contains(n.Id) && n.Enabled &&
                             (!gated.Contains(n.Id) || gateIds.Contains(s.MonitorId)) &&
                             !initial.Contains(n.Id) && (!waiting.Contains(n.Id) || s.NextUtc < overdue) &&
                             n.CheckRevision == s.TargetRevision && m.Revision == s.MonitorRevision &&
                             (n.ProbeId == null || local.Contains(n.ProbeId.Value))
                         orderby s.NextUtc
                         select new { State = s, n.Address, n.ProbeId, n.ServiceCredentialId, n.AvailabilityCheckId, n.SnmpCredentialId, Monitor = m }).Take(256).ToListAsync(ct);
        probeSlots ??= [];
        var remaining = capacity - jobs.Count;
        foreach (var item in due)
        {
            if (remaining <= 0) break;
            // Each destination uses one slot for its three sequential pings.
            var slots = item.Monitor.Type == MonitorType.Internet
                ? ((NetworkSettings)item.Monitor.ReadSettings()).Internet?.Destinations.Length ?? 1 : 1;
            if (slots > remaining || item.ProbeId is int probe && probeSlots.GetValueOrDefault(probe) + slots > 4) continue;
            var state = item.State;
            if (gateByTarget.TryGetValue(state.TargetId, out var gate) && gate.MonitorId != state.MonitorId) continue;
            remaining -= slots;
            if (item.ProbeId is int owner) probeSlots[owner] = probeSlots.GetValueOrDefault(owner) + slots;
            state.Lease = Guid.NewGuid();
            state.NextUtc = now.AddSeconds(45);
            jobs.Add(new(state.TargetId, state.MonitorId, state.Lease, item.ProbeId,
                item.ProbeId is int id ? ready[id] : Guid.Empty, item.Address, item.Monitor, Slots: slots, CredentialId: item.ServiceCredentialId,
                Availability: gate != null, ConfirmSnmp: gate != null && item.AvailabilityCheckId == DeviceAvailability.Automatic &&
                    item.SnmpCredentialId != null && item.Monitor.Type == MonitorType.Ping));
        }
        if (remaining > 0)
            await ClaimPortsAsync(db, jobs, jobs.Count + remaining, probeSlots, ready, [.. blocked, .. gated], initial, waiting, now, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return jobs;
    }

    private sealed record Binding(SnmpAccess? Access, int? TemplateId, SnmpHardwarePlan? Plan, SnmpHardware? Previous);

    private async Task<Binding?> ResolveSnmpAsync(NetworkJob job, NetworkSettings settings, CancellationToken ct)
    {
        if (protector == null) return null;
        await using var db = await factory.CreateContextAsync();
        // Recheck the lease and credential destination immediately before dispatch.
        var row = await (from n in db.Set<NetworkTarget>()
            join s in db.Set<NetworkCheckState>() on n.Id equals s.TargetId
            join c in db.ManagedCredentials.IgnoreQueryFilters() on n.SnmpCredentialId equals c.Id
            where n.Enabled && n.Id == job.TargetId && n.ProbeId == job.ProbeId && n.Address == job.Host &&
                (!job.ConfirmSnmp || n.AvailabilityCheckId == DeviceAvailability.Automatic) &&
                s.Lease == job.Lease && s.MonitorId == job.MonitorId && s.TargetRevision == n.CheckRevision &&
                c.Kind != CredentialKind.Password && n.Profiles.Any(p => p.Network && p.Enabled &&
                    (p.DirectCheckId != null || !n.ExcludedChecks.Contains(job.MonitorId)) && p.Monitors.Any(m => m.Id == job.MonitorId && m.Revision == s.MonitorRevision && m.Type == job.Definition!.Type))
            select new { n.SnmpPort, n.SnmpTemplateId, Plan = n.SnmpTemplate!.PlanJson, Credential = c, s.HardwareJson }).SingleOrDefaultAsync(ct);
        if (row == null) return null;
        settings.Port = row.SnmpPort;
        return new(ManagedCredentialAdministration.ReadSnmp(row.Credential, protector), row.SnmpTemplateId,
            row.Plan == null ? null : System.Text.Json.JsonSerializer.Deserialize<SnmpHardwarePlan>(row.Plan),
            row.HardwareJson == null ? null : System.Text.Json.JsonSerializer.Deserialize<SnmpHardware>(row.HardwareJson));
    }

    private async Task<bool?> ConfirmSnmpAsync(NetworkJob job, CancellationToken ct)
    {
        // Reuse a recent system poll from the same device configuration, even if its alert threshold was crossed.
        var now = clock.GetUtcNow().UtcDateTime;
        await using (var db = await factory.CreateContextAsync())
        {
            var last = await (from s in db.Set<NetworkCheckState>()
                join n in db.Set<NetworkTarget>() on s.TargetId equals n.Id
                join m in db.Set<MonitorDefinition>() on s.MonitorId equals m.Id
                where n.Id == job.TargetId && n.Address == job.Host && n.ProbeId == job.ProbeId &&
                    n.CheckRevision == s.TargetRevision && s.MonitorRevision == m.Revision &&
                    m.Type == MonitorType.SnmpSystem && s.CheckedUtc >= now.AddSeconds(-60) &&
                    NetworkAssignments.Targets(db).Any(a => a.DeviceId == -n.Id && a.MonitorId == m.Id)
                orderby s.CheckedUtc descending
                select new { s.SnmpCollectedUtc, s.CheckedUtc }).FirstOrDefaultAsync(ct);
            if (last != null && last.SnmpCollectedUtc == last.CheckedUtc) return true;
        }
        // ICMP failed and there is no current proof of life. Request system identity only, never a second interface walk.
        var settings = new NetworkSettings { TimeoutSeconds = 3, Retries = 1 };
        var binding = await ResolveSnmpAsync(job, settings, ct);
        if (binding?.Access?.Valid() != true) return null;
        var request = new NetworkRequest(Guid.NewGuid(), job.DeviceGuid, clock.GetUtcNow().AddSeconds(7),
            job.Host, MonitorType.SnmpSystem, settings, binding.Access, DiscoverInterfaces: false);
        var result = await source.RunAsync(job.ProbeId, request, ct);
        return result?.Outcome switch
        {
            NetworkOutcome.Available when result.SystemInfo?.Valid() == true => true,
            NetworkOutcome.NoResponse or NetworkOutcome.ConnectionFailed or NetworkOutcome.ResolutionFailed => false,
            _ => null
        };
    }

    private async Task<ServiceAccess?> ResolveServiceAsync(NetworkJob job, CancellationToken ct)
    {
        if (protector == null) return null;
        await using var db = await factory.CreateContextAsync();
        var row = await (from n in db.Set<NetworkTarget>()
            join s in db.Set<NetworkCheckState>() on n.Id equals s.TargetId
            join c in db.ManagedCredentials on n.ServiceCredentialId equals c.Id
            where n.Enabled && n.IsService && n.Id == job.TargetId && n.ProbeId == job.ProbeId && n.Address == job.Host &&
                c.Id == job.CredentialId && s.Lease == job.Lease && s.MonitorId == job.MonitorId &&
                s.TargetRevision == n.CheckRevision && n.Profiles.Any(p => p.Network && p.Enabled &&
                    p.Monitors.Any(m => m.Id == job.MonitorId && m.Revision == s.MonitorRevision && m.Revision == job.Definition!.Revision))
            select c).SingleOrDefaultAsync(ct);
        if (row == null) return null;
        return new ServiceAccess { Username = row.Username, Secret = protector.Unprotect(row.PasswordEncrypted) };
    }

    internal async Task ExecuteAsync(NetworkJob job, CancellationToken ct)
    {
        if (job.WatchId.HasValue) { await ExecutePortAsync(job, ct); return; }
        var settings = (NetworkSettings?)job.Definition?.ReadSettings();
        var system = job.Definition?.Type == MonitorType.SnmpSystem;
        var numeric = job.Definition?.Type == MonitorType.SnmpValue;
        var inventory = numeric && settings?.Metric?.FromInventory == true;
        var snmp = system || numeric && !inventory;
        var binding = snmp ? await ResolveSnmpAsync(job, settings!, ct) : null;
        var access = job.CredentialId != null && settings?.CanUseAccess(job.Definition!.Type) == true
            ? await ResolveServiceAsync(job, ct) : null;
        var start = clock.GetUtcNow();
        var plan = system ? binding?.Plan : null;
        var hasMappings = plan?.Metrics.Count > 0;
        if (plan != null && binding?.Previous is { } last && !last.Truncated && last.RetryMissingUtc > start.UtcDateTime)
        {
            var keys = last.Readings.Select(r => r.Key).ToHashSet();
            plan.Metrics.RemoveAll(m => m.Source is MetricSource.Column or MetricSource.Scalar && !keys.Contains(m.Key));
        }
        var request = new NetworkRequest(Guid.NewGuid(), job.DeviceGuid, start.AddSeconds((settings?.TimeoutSeconds ?? 2) + 4),
            job.Host, job.Definition?.Type ?? default, settings, binding?.Access, DiscoverInterfaces: system, Hardware: plan?.Valid() == true ? plan : null, Access: access);
        var measureLoss = request.Type == MonitorType.Ping && settings?.MaxLossPercent != null;
        var internet = (measureLoss || request.Type == MonitorType.Internet) && settings != null
            ? await InternetPoll.RunAsync(source, clock, job.ProbeId, job.DeviceGuid, settings, ct, measureLoss ? job.Host : null) : null;
        var reply = measureLoss || request.Type == MonitorType.Internet
            ? new NetworkReply(request.Id, internet?.Outcome ?? NetworkOutcome.Unavailable, internet?.Latency ?? 0)
            : job.CredentialId != null && access == null ? null
            : inventory ? null : snmp && binding?.Access?.Valid() != true ? new NetworkReply(request.Id, NetworkOutcome.SnmpNotConfigured, 0)
            : await source.RunAsync(job.ProbeId, request, ct);
        var confirm = job.ConfirmSnmp && reply?.Outcome is NetworkOutcome.NoResponse or NetworkOutcome.ConnectionFailed
            or NetworkOutcome.ResolutionFailed or NetworkOutcome.Unavailable;
        var confirmed = confirm ? await ConfirmSnmpAsync(job, ct) : null;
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
                    p.Enabled && p.Network && (p.DirectCheckId != null || !n.ExcludedChecks.Contains(job.MonitorId)) && p.Monitors.Any(m => m.Id == job.MonitorId && m.Revision == state.MonitorRevision)), ct);
            if (target == null || binding != null && target.SnmpTemplateId != binding.TemplateId) return;
            var monitor = job.Definition!;
            state.NextUtc = start.UtcDateTime.AddSeconds(monitor.SampleSeconds);
            state.Lease = Guid.Empty;
            if (inventory)
            {
                // Use only the latest fresh successful system poll for this binding. Never send a virtual OID to a probe.
                var sample = await (from a in NetworkAssignments.Targets(db)
                    join m in db.Set<MonitorDefinition>() on a.MonitorId equals m.Id
                    join s in db.Set<NetworkCheckState>() on new { TargetId = target.Id, MonitorId = m.Id }
                        equals new { s.TargetId, s.MonitorId }
                    where a.DeviceId == -target.Id && m.Type == MonitorType.SnmpSystem &&
                        s.TargetRevision == target.CheckRevision && s.MonitorRevision == m.Revision
                    orderby s.CheckedUtc descending
                    select new { s.Healthy, s.HardwareJson, s.SnmpCollectedUtc, m.SampleSeconds }).FirstOrDefaultAsync(ct);
                if (sample is { Healthy: true, HardwareJson: not null, SnmpCollectedUtc: DateTime at } &&
                    at >= now.AddSeconds(-2 * sample.SampleSeconds - 30))
                {
                    var hw = System.Text.Json.JsonSerializer.Deserialize<SnmpHardware>(sample.HardwareJson);
                    double? readingValue = settings!.Metric!.Preset switch
                    {
                        SnmpPreset.Template when settings.Metric.TemplateId == target.SnmpTemplateId => hw?.Readings.FirstOrDefault(r => r.Key == settings.Metric.TemplateKey &&
                            (r.Index ?? "") == (settings.Metric.RowIndex ?? ""))?.Value,
                        SnmpPreset.HardwareCpu => hw?.Cpu,
                        SnmpPreset.HardwareMemory => hw?.Memory,
                        SnmpPreset.HardwareTemperature => hw?.Celsius,
                        SnmpPreset.HardwarePower when hw?.Budget > 0 => 100 * hw.Watts / hw.Budget,
                        _ => null
                    };
                    reply = new NetworkReply(request.Id, NetworkOutcome.Available, 0, RawValue: readingValue);
                }
            }
            bool? success = reply == null || reply.Outcome is NetworkOutcome.Unavailable or NetworkOutcome.Blocked or NetworkOutcome.SnmpNotConfigured
                ? null : reply.Outcome == NetworkOutcome.Available;
            string? dnsStatus = null;
            if (monitor.Type == MonitorType.Dns)
            {
                state.DnsAnswers = success == null ? null : reply?.DnsAnswers;
                if (settings?.Dns is { } dns && success == true)
                {
                    // Older probes can resolve an address but cannot prove they queried the selected resolver and type.
                    if (reply?.DnsAnswers is not { Length: > 0 } answers)
                    {
                        success = null;
                        dnsStatus = "DnsResultsUnavailable";
                    }
                    else
                    {
                        state.DnsAnswers = dns.Normalize(answers);
                        if (!dns.Matches(state.DnsAnswers))
                        {
                            success = false;
                            dnsStatus = "DnsMismatch";
                        }
                        else if (dns.AlertOnChange)
                        {
                            state.DnsBaseline ??= state.DnsAnswers.ToArray();
                            if (!state.DnsAnswers.SequenceEqual(state.DnsBaseline))
                            {
                                success = false;
                                dnsStatus = "DnsChanged";
                            }
                        }
                    }
                }
            }
            var metric = numeric ? settings!.Metric : null;
            var reading = success == true ? metric?.ConvertReading(reply!.RawValue, reply.Capacity) : null;
            // A missing OID has no threshold state. A separate availability check handles device outages.
            if (numeric) success = reading.HasValue ? !metric!.Triggered(reading.Value) : null;
            state.PacketLoss = internet?.Loss;
            state.ServiceInfoJson = reply?.Info == null ? null : System.Text.Json.JsonSerializer.Serialize(reply.Info);
            string? violation = null;
            if (success == true && settings?.AlertOnReplacement == true)
            {
                if (reply?.Info?.Fingerprint is not { } current) success = null;
                else
                {
                    state.FingerprintBaseline ??= current;
                    if (state.FingerprintBaseline != current) violation = "IdentityChanged";
                }
            }
            if (success == true && settings?.MaxMilliseconds is int limit && reply!.Milliseconds > limit)
                violation ??= "SlowResponse";
            if (success == true && settings?.MaxLossPercent is int maximum && internet?.Loss > maximum)
                violation ??= "ExcessLoss";
            if (violation != null) success = false;
            if (confirm && (confirmed == true || success != null)) success = confirmed;
            var threshold = DeviceAvailability.IsPingThreshold(target.AvailabilityCheckId, monitor.Type, violation);
            var outageCheck = job.Availability && !threshold;
            if (success != null) state.AwaitingRecheck = false;
            var availability = success == false && !threshold && !target.IsService &&
                (NetworkDependencies.IsAvailability(monitor.Type) || state.Healthy != false)
                ? (await DeviceAvailability.GatesAsync(db, now, ct, target.Id)).SingleOrDefault() : null;
            if (availability?.MonitorId == monitor.Id)
            {
                // Revoke outstanding leases under the target lock. Old results must never open or clear incidents.
                await db.Set<NetworkCheckState>().Where(s => s.TargetId == target.Id && s.MonitorId != monitor.Id &&
                        (!s.AwaitingRecheck || s.Lease != Guid.Empty || s.CheckedUtc != null))
                    .ExecuteUpdateAsync(u => u.SetProperty(s => s.AwaitingRecheck, true)
                        .SetProperty(s => s.Lease, Guid.Empty).SetProperty(s => s.NextUtc, now)
                        .SetProperty(s => s.Healthy, (bool?)null).SetProperty(s => s.CheckedUtc, (DateTime?)null)
                        .SetProperty(s => s.SinceUtc, (DateTime?)null), ct);
                await db.Set<PortWatch>().Where(w => w.TargetId == target.Id && w.Enabled &&
                        (!w.AwaitingRecheck || w.Lease != Guid.Empty))
                    .ExecuteUpdateAsync(u => u.SetProperty(w => w.AwaitingRecheck, true)
                        .SetProperty(w => w.Lease, Guid.Empty).SetProperty(w => w.NextUtc, now)
                        .SetProperty(w => w.ReadingJson, (string?)null).SetProperty(w => w.InBps, (double?)null)
                        .SetProperty(w => w.OutBps, (double?)null), ct);
                await db.Set<PortAlertRule>().Where(r => r.Watch.TargetId == target.Id &&
                        (r.SinceUtc != null || r.CriticalSinceUtc != null))
                    .ExecuteUpdateAsync(u => u.SetProperty(r => r.SinceUtc, (DateTime?)null)
                        .SetProperty(r => r.CriticalSinceUtc, (DateTime?)null), ct);
            }
            if (job.Availability && state.Healthy == false && success == false &&
                threshold != DeviceAvailability.IsPingThreshold(target.AvailabilityCheckId, monitor.Type, state.Detail))
            {
                // Switching between a slow reply and an outage starts a different alert and duration.
                var prior = await db.Set<MonitorIncident>().SingleOrDefaultAsync(a => a.DeviceId == -target.Id &&
                    a.MonitorId == monitor.Id && a.ClosedUtc == null, ct);
                if (prior != null) await AlertLifecycle.RetireAsync(db, prior, now, ct);
                state.SinceUtc = null;
            }
            if (state.SinceUtc == null || state.Healthy != success || state.CheckedUtc == null || state.CheckedUtc < now.AddSeconds(-2 * monitor.SampleSeconds))
                state.SinceUtc = now;
            if (system && success == true)
            {
                state.SnmpSystemJson = System.Text.Json.JsonSerializer.Serialize(reply!.SystemInfo);
                var elapsed = (now - (state.SnmpCollectedUtc ?? now)).TotalSeconds;
                var hardware = plan == null ? null : reply.Hardware?.ForPlan(plan, binding?.Previous,
                    elapsed <= 2 * monitor.SampleSeconds + 30 ? elapsed : 0);
                // A device may implement none of a template's optional columns. Preserve its
                // retry deadline even when the last supported reading disappeared.
                if (hardware == null && hasMappings && plan?.Metrics.All(m => m.Source is MetricSource.Column or MetricSource.Scalar) == true)
                    hardware = new SnmpHardware(null, null, null, null, null);
                if (hardware != null && plan != null)
                {
                    var retry = binding?.Previous?.RetryMissingUtc;
                    hardware = hardware with { RetryMissingUtc = retry > now ? retry : now.AddMinutes(15) };
                    var record = plan.Metrics.Where(x => x.History).ToDictionary(x => x.Key);
                    foreach (var point in hardware.Readings)
                    {
                        if (point.Value == null || !record.TryGetValue(point.Key, out var mapping)) continue;
                        db.Add(new NetworkSample { TargetId = target.Id, MonitorId = monitor.Id, TargetRevision = target.CheckRevision,
                            MonitorRevision = monitor.Revision, AtUtc = now, Reading = point.Value,
                            TemplateMetric = $"{target.SnmpTemplateId}:{point.Identity}", MetricName = point.Title(mapping), MetricUnit = mapping.Unit });
                    }
                }
                state.HardwareJson = hardware == null ? null : System.Text.Json.JsonSerializer.Serialize(hardware);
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
            state.Milliseconds = !confirm && !inventory && (success == true || violation != null || reading != null || reply?.Outcome == NetworkOutcome.ClockSkew) ? reply!.Milliseconds : null;
            state.Detail = (reply?.Outcome ?? NetworkOutcome.Unavailable).ToString() +
                (reply?.Value is int value ? $" ({value})" : "");
            if (confirmed == true) state.Detail = "SnmpConfirmed";
            string? metricDetail = null;
            if (monitor.Type == MonitorType.Dns)
            {
                state.Detail = dnsStatus ?? state.Detail;
                if (state.DnsAnswers != null)
                {
                    state.Milliseconds = reply!.Milliseconds;
                    var values = string.Join(", ", state.DnsAnswers);
                    metricDetail = $"{state.Detail} · {settings!.Dns?.RecordType.ToString() ?? "DNS"} · {values}";
                    if (dnsStatus == "DnsChanged") metricDetail += $" · Baseline {string.Join(", ", state.DnsBaseline!)}";
                    if (metricDetail.Length > 2048) metricDetail = metricDetail[..2047] + "…";
                }
            }
            if (monitor.Type == MonitorType.CertificateExpiry)
            {
                state.Detail = (reply?.Outcome ?? NetworkOutcome.Unavailable).ToString();
                state.CertificateDaysRemaining = reply?.Value;
                state.CertificateSubject = reply?.CertificateSubject;
                state.CertificateExpiresUtc = reply?.CertificateExpiresUtc?.UtcDateTime;
                if (state.CertificateDaysRemaining is int days)
                {
                    metricDetail = $"{state.Detail} · {days} days remaining";
                    if (state.CertificateExpiresUtc is DateTime expiry) metricDetail += $" · Expires {expiry:yyyy-MM-dd HH:mm:ss} UTC";
                    if (!string.IsNullOrWhiteSpace(state.CertificateSubject)) metricDetail += $" · Subject {state.CertificateSubject}";
                }
            }
            if (reply?.Info?.OffsetMilliseconds is double offset)
                metricDetail = $"{state.Detail} · {offset:0.##} ms offset · stratum {reply.Info.Stratum}";
            if (measureLoss) state.Milliseconds = internet?.Latency;
            if (internet != null && !measureLoss)
            {
                state.InternetJson = System.Text.Json.JsonSerializer.Serialize(internet.Results);
                state.Milliseconds = internet.Latency;
                if (internet.Outcome == NetworkOutcome.NoResponse) state.Detail = "BelowMinimum";
                state.Detail += $" ({internet.Successful}/{internet.Results.Length})";
                metricDetail = $"{internet.Successful}/{internet.Results.Length} destinations responding, minimum {internet.Minimum}";
                if (internet.Loss is double loss) metricDetail += $", {loss:0.#}% packet loss";
            }
            if (reading != null)
            {
                var status = success == true ? "MetricNormal" : "MetricTriggered";
                var formatted = $"{reading.Value:G10} {metric!.Unit.Trim()}".TrimEnd();
                state.Detail = $"{status} ({formatted})";
                metricDetail = success == true ? formatted :
                    $"{formatted} · {metric.Comparison} {metric.Threshold:G10} {metric.Unit}".TrimEnd();
            }
            else if (numeric && reply?.Outcome == NetworkOutcome.Available) state.Detail = "MetricMissing";
            if (violation != null)
            {
                state.Detail = violation;
                metricDetail = violation switch
                {
                    "SlowResponse" => $"{violation} · {reply!.Milliseconds:0.##} ms > {settings!.MaxMilliseconds} ms",
                    "ExcessLoss" => $"{violation} · {internet!.Loss:0.##}% > {settings!.MaxLossPercent}%",
                    _ => $"{violation} · SHA256 {reply!.Info!.Fingerprint}"
                };
            }
            if (settings!.TrackLatency && (!target.IsService || NetworkEdit.SupportsServiceHistory(monitor.Type)))
            {
                var loss = internet?.Loss;
                // A single ping contributes one observation. Do not count probe or DNS errors as lost packets.
                if (target.IsService && monitor.Type == MonitorType.Ping && internet == null)
                    loss = reply?.Outcome switch { NetworkOutcome.Available => 0, NetworkOutcome.NoResponse => 100, _ => null };
                var sampleReading = monitor.Type == MonitorType.Ntp ? reply?.Info?.OffsetMilliseconds : reading;
                var record = monitor.Type == MonitorType.Ntp
                    ? sampleReading != null && reply?.Outcome is NetworkOutcome.Available or NetworkOutcome.ClockSkew
                    : numeric ? reading != null : internet != null ? loss != null : !confirm && (success == true || violation != null || loss != null);
                if (record)
                    db.Add(new NetworkSample { TargetId = target.Id, MonitorId = monitor.Id, TargetRevision = target.CheckRevision,
                        MonitorRevision = monitor.Revision, AtUtc = now, Milliseconds = reply!.Milliseconds, PacketLoss = loss, Reading = sampleReading });
            }
            var canAlert = outageCheck ? target.OfflineAlerts || success == true :
                !monitor.AutomaticSnmp || target.AvailabilityCheckId == DeviceAvailability.Automatic;
            if (canAlert && success != null && state.SinceUtc <= now.AddSeconds(-(success.Value ? settings!.RecoverySeconds : settings!.DurationSeconds)))
            {
                // If a sibling fails between availability polls, verify the device before alerting.
                // Only the first failure schedules a retry, so an independent fault cannot loop.
                if (!success.Value && state.SinceUtc == now && availability != null && availability.MonitorId != monitor.Id &&
                    (availability.CheckedUtc == null || availability.CheckedUtc < start.UtcDateTime.AddSeconds(-5)))
                {
                    await db.Set<NetworkCheckState>().Where(s => s.TargetId == target.Id &&
                            s.MonitorId == availability.MonitorId && s.Lease == Guid.Empty && s.NextUtc > now)
                        .ExecuteUpdateAsync(u => u.SetProperty(s => s.NextUtc, now), ct);
                    state.NextUtc = now;
                    await db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    return;
                }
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
                    await AlertLifecycle.ApplyAsync(db, -target.Id, target.Name, monitor.Id,
                        outageCheck && target.AvailabilityCheckId != null ? $"Device offline ({monitor.Name})" : monitor.Name, monitor.Revision,
                        now, success.Value ? null : job.Availability && monitor.AutomaticSnmp ? MonitorSeverity.Critical : settings.Severity,
                        null, ct, metricDetail ?? state.Detail);
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
