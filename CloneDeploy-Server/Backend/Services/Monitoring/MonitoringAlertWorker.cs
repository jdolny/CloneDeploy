using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed class OfflineMonitor(TimeProvider clock)
{
    private sealed record Sample(bool Offline, DateTime Since, DateTime Next);
    private readonly Dictionary<(int Device, int Monitor, Guid Revision), Sample> samples = [];

    internal async Task EvaluateAsync(CloneDeployDbContext db, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var definitions = await db.Set<MonitorDefinition>().AsNoTracking()
            .Where(m => m.Type == MonitorType.DeviceOffline).ToDictionaryAsync(m => m.Id, ct);
        if (definitions.Count == 0) { samples.Clear(); return; }

        var ids = definitions.Keys.ToArray();
        var cutoff = now - AgentConnectionService.PresenceLifetime;
        var certificates = AgentConnectionService.ActiveCertificates(db, now);
        var online = db.SocketConnections.Where(s => s.LastSeenAtUtc > cutoff &&
            certificates.Any(c => c.Id == s.AgentCertificateId && c.DeviceId == s.DeviceId));
        var targets = await (from t in AlertLifecycle.Targets(db)
                             join d in db.Devices on t.DeviceId equals d.Id
                             where ids.Contains(t.MonitorId)
                             select new { t.DeviceId, t.DeviceName, t.MonitorId, t.Revision,
                                 Online = d.LastCheckinAtUtc > cutoff || online.Any(s => s.DeviceId == d.Id) })
            .Distinct().ToListAsync(ct);
        var active = (await db.Set<MonitorIncident>().Where(a => a.ClosedUtc == null && ids.Contains(a.MonitorId))
            .Select(a => new { a.DeviceId, a.MonitorId, a.Revision }).ToListAsync(ct))
            .Select(a => (a.DeviceId, a.MonitorId, a.Revision)).ToHashSet();
        var live = targets.Select(t => (t.DeviceId, t.MonitorId, t.Revision)).ToHashSet();
        foreach (var key in samples.Keys.Where(k => !live.Contains(k)).ToArray()) samples.Remove(key);
        var blocked = (await NetworkDependencies.ReadAsync(db, now, ct)).Blocked;
        var settings = definitions.ToDictionary(p => p.Key, p => (ConditionSettings)p.Value.ReadSettings());
        foreach (var t in targets)
        {
            var key = (t.DeviceId, t.MonitorId, t.Revision);
            if (blocked.Contains(t.DeviceId)) { samples.Remove(key); continue; }
            var definition = definitions[t.MonitorId];
            if (definition.Revision != t.Revision) continue;
            var check = settings[t.MonitorId];
            var offline = !t.Online;
            // Start timing at the first confirmed absence, including after a server restart.
            if (!samples.TryGetValue(key, out var sample) || sample.Offline != offline)
                sample = new Sample(offline, now, now);
            else if (now < sample.Next) continue;
            samples[key] = sample with { Next = now.AddSeconds(definition.SampleSeconds) };
            if (active.Contains(key) == offline ||
                (now - sample.Since).TotalSeconds < (offline ? check.DurationSeconds : check.RecoverySeconds)) continue;
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await AlertLifecycle.LockAsync(db, t.DeviceId, ct);
            await AlertLifecycle.ApplyAsync(db, t.DeviceId, t.DeviceName, t.MonitorId, definition.Name,
                t.Revision, now, offline ? check.Severity : null, null, ct);
            await tx.CommitAsync(ct);
            db.ChangeTracker.Clear();
        }
    }
}

public sealed class MonitoringAlertWorker(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<MonitoringAlertWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var offline = new OfflineMonitor(clock);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10), clock);
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var factory = scope.ServiceProvider.GetRequiredService<ICloneDeployDbFactory>();
                await using var db = await factory.CreateContextAsync();
                await db.Database.OpenConnectionAsync(ct);
                if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock(68333, 0) AS \"Value\"").SingleAsync(ct)) continue;
                try
                {
                    await offline.EvaluateAsync(db, ct);
                    await scope.ServiceProvider.GetRequiredService<MonitorNotifications>().EvaluateAsync(db, ct);
                }
                finally { await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_unlock(68333, 0)", CancellationToken.None); }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { logger.LogError(ex, "Monitoring alert evaluation failed"); }
        }
    }
}
