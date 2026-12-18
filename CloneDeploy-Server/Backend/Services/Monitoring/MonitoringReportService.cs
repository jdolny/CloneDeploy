using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed class MonitoringReportService(ICloneDeployDbFactory factory, TimeProvider clock)
{
    public async Task<bool> SaveAsync(int deviceId, MonitoringReport[] batch, CancellationToken ct)
    {
        if (batch.Length is 0 or > MonitoringReport.BatchLimit || batch.Any(r => r == null || !r.Valid()) ||
            batch.Select(r => r.Id).Distinct().Count() != batch.Length) return false;

        await using var db = await factory.CreateContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(682947234, {deviceId})", ct);
        var os = await DeviceGroupMembershipQuery.AllDevices(db).Where(d => d.Id == deviceId)
            .Select(d => d.AgentPlatform).SingleOrDefaultAsync(ct);
        if (os == null) return false;
        var monitorIds = batch.Select(r => r.MonitorId).Distinct().ToArray();
        var rules = await MonitoringConfigurationService.PerformanceDefinitions(db, deviceId, os)
            .Where(m => monitorIds.Contains(m.Id)).Select(m => new { m.Id, m.Revision, m.Reporting })
            .ToDictionaryAsync(m => m.Id, ct);
        var ids = batch.Select(r => r.Id).ToArray();
        var seen = await db.Set<MonitorReading>().Where(r => r.DeviceId == deviceId && ids.Contains(r.ReportId))
            .Select(r => r.ReportId).ToHashSetAsync(ct);
        var alerts = batch.Any(r => r.Transition != null)
            ? await db.Set<ActiveMonitorAlert>().Where(a => a.DeviceId == deviceId && monitorIds.Contains(a.MonitorId)).ToDictionaryAsync(a => a.MonitorId, ct)
            : [];
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var report in batch)
        {
            // A retry can arrive after a profile change. Acknowledge obsolete entries without storing them.
            if (seen.Contains(report.Id) || !rules.TryGetValue(report.MonitorId, out var rule) || rule.Revision != report.Revision ||
                report.Transition == null && rule.Reporting == MonitorReporting.AlertsOnly || report.ObservedUtc < now.AddDays(-30) ||
                report.ObservedUtc > now.AddMinutes(5)) continue;
            db.Add(new MonitorReading
            {
                DeviceId = deviceId, ReportId = report.Id, MonitorId = rule.Id, Revision = rule.Revision,
                ObservedUtc = report.ObservedUtc, ReceivedUtc = now, Count = report.Count,
                Minimum = report.Minimum, Average = report.Average, Maximum = report.Maximum,
                Previous = report.Transition?.Previous, Current = report.Transition?.Current
            });
            if (report.Transition is not { } change) continue;
            if (alerts.TryGetValue(rule.Id, out var active) && active.Revision == rule.Revision &&
                active.ObservedUtc > report.ObservedUtc) continue;
            if (change.Current is not { } severity)
            {
                if (alerts.Remove(rule.Id, out var old)) db.Remove(old);
                continue;
            }
            if (active == null)
            {
                alerts[rule.Id] = active = new ActiveMonitorAlert { DeviceId = deviceId, MonitorId = rule.Id };
                db.Add(active);
            }
            active.Revision = rule.Revision;
            active.Severity = severity;
            active.ObservedUtc = report.ObservedUtc;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}

public sealed class MonitoringRetention(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<MonitoringRetention> logger) : BackgroundService
{
    internal static Task<int> ExpireBatchAsync(CloneDeployDbContext db, DateTime cutoff, CancellationToken ct) =>
        db.Set<MonitorReading>().Where(r => r.ReceivedUtc < cutoff)
            .OrderBy(r => r.ReceivedUtc).Take(5000).ExecuteDeleteAsync(ct);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1), clock);
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await using var db = await scope.ServiceProvider.GetRequiredService<ICloneDeployDbFactory>().CreateContextAsync();
                var cutoff = clock.GetUtcNow().UtcDateTime.AddDays(-30);
                while (await ExpireBatchAsync(db, cutoff, ct) == 5000)
                    await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Could not expire monitoring readings");
            }
        }
    }
}
