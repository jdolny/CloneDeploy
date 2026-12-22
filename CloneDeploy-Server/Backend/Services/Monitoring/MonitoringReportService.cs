using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed class MonitoringReportService(ICloneDeployDbFactory factory, TimeProvider clock)
{
    public async Task<bool> SaveAsync(int deviceId, MonitoringReport[] batch, CancellationToken ct)
    {
        if (batch.Length is 0 or > MonitoringReport.BatchLimit || batch.Any(r => r == null || !r.Valid(allowLoad: true)) ||
            batch.Select(r => r.Id).Distinct().Count() != batch.Length) return false;

        await using var db = await factory.CreateContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AlertLifecycle.LockAsync(db, deviceId, ct);
        var device = await DeviceGroupMembershipQuery.AllDevices(db).Where(d => d.Id == deviceId)
            .Select(d => new { d.AgentPlatform, d.Name }).SingleOrDefaultAsync(ct);
        if (device == null) return false;
        var monitorIds = batch.Select(r => r.MonitorId).Distinct().ToArray();
        var rules = await MonitoringConfigurationService.AgentDefinitions(db, deviceId, device.AgentPlatform)
            .Where(m => monitorIds.Contains(m.Id)).Select(m => new { m.Id, m.Name, m.Revision, m.Reporting, m.Type, Settings = m.Type == MonitorType.LoadAverage ? m.SettingsJson : null })
            .ToDictionaryAsync(m => m.Id, ct);
        var ids = batch.Select(r => r.Id).ToArray();
        var seen = await db.Set<MonitorReading>().Where(r => r.DeviceId == deviceId && ids.Contains(r.ReportId))
            .Select(r => r.ReportId).ToHashSetAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var report in batch.OrderBy(r => r.ObservedUtc))
        {
            // A retry can arrive after a profile change. Acknowledge obsolete entries without storing them.
            if (seen.Contains(report.Id) || !rules.TryGetValue(report.MonitorId, out var rule) || rule.Revision != report.Revision ||
                report.Transition == null && rule.Reporting == MonitorReporting.AlertsOnly || report.ObservedUtc < now.AddDays(-30) ||
                report.ObservedUtc > now.AddMinutes(5)) continue;
            if (rule.Type != MonitorType.LoadAverage && report.Maximum > 100) return false;
            var performance = MonitorCatalog.Get(rule.Type).SupportsHistory;
            if (report.FileHash != null && !MonitorCatalog.Get(rule.Type).HasBaseline ||
                performance && report.Detail != null || !performance && report.Transition == null) continue;
            db.Add(new MonitorReading
            {
                DeviceId = deviceId, ReportId = report.Id, MonitorId = rule.Id, Revision = rule.Revision,
                ObservedUtc = report.ObservedUtc, ReceivedUtc = now, Count = report.Count,
                Minimum = report.Minimum, Average = report.Average, Maximum = report.Maximum,
                Previous = report.Transition?.Previous, Current = report.Transition?.Current
            });
            if (report.Transition is { } change)
                await AlertLifecycle.ApplyAsync(db, deviceId, device.Name, rule.Id, rule.Name, rule.Revision,
                    report.ObservedUtc, change.Current, performance ? report.Average : null, ct, report.Detail, report.FileHash,
                    rule.Settings == null ? null : ((LoadAverageSettings)MonitorCatalog.Decode(rule.Type, rule.Settings)).Unit());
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
                while (await db.Set<PortSample>().Where(s => s.AtUtc < cutoff).OrderBy(s => s.AtUtc)
                    .Take(5000).ExecuteDeleteAsync(ct) == 5000) await Task.Delay(TimeSpan.FromSeconds(1), ct);
                while (await db.Set<NetworkSample>().Where(s => s.AtUtc < cutoff).OrderBy(s => s.Id)
                    .Take(5000).ExecuteDeleteAsync(ct) == 5000) await Task.Delay(TimeSpan.FromSeconds(1), ct);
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
