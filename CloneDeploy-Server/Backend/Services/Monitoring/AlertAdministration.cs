using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed record AlertPage(int Total, List<MonitorIncident> Items);
public sealed record AlertConfiguration(List<MonitorNotificationRule> Rules, List<MonitorMaintenance> Windows, MonitoringProtection Protection);
public sealed record AlertTargets(List<MonitoringOption> Profiles, List<MonitoringOption> Devices,
    List<MonitoringOption> Groups, List<MonitoringOption> Recipients)
{
    public List<MonitoringOption> NetworkDevices { get; init; } = [];
    public List<MonitoringOption> Services { get; init; } = [];
}

public sealed partial class MonitoringAdministration
{
    private static readonly MonitorType[] SecurityChecks = MonitorCatalog.Entries.Where(s => s.Category == MonitorCategory.Security ||
        s.Type == MonitorType.FileChanged).Select(s => s.Type).ToArray();

    private static IQueryable<MonitorIncident> SecurityFilter(CloneDeployDbContext db, IQueryable<MonitorIncident> source,
        DashboardCard? card)
    {
        if (card == null || !DashboardLayout.Security(card.Value)) return source;
        if (card == DashboardCard.PendingChanges)
            return source.Where(a => a.FileHash != null && a.BaselineAcceptedUtc == null && a.ClosedUtc == null);
        if (card == DashboardCard.ProtectionDisabled)
            return source.Where(a => a.CheckType == MonitorType.DefenderDisabled || a.CheckType == MonitorType.FirewallDisabled);
        if (card == DashboardCard.AuthenticationFailures)
            return source.Where(a => a.CheckType == MonitorType.FailedLogins ||
                (a.CheckType == MonitorType.SecurityEvent || a.CheckType == MonitorType.SecurityJournal || a.CheckType == MonitorType.SecurityWeb)
                && db.Set<MonitorDefinition>().Any(m => m.Id == a.MonitorId && m.Revision == a.Revision &&
                    EF.Functions.JsonContains(m.SettingsJson, "{\"authentication\":true}")));
        return source.Where(a => a.CheckType != null && SecurityChecks.Contains(a.CheckType.Value));
    }

    public Task<ServiceResult<AlertPage>> AlertsAsync(bool history, string? search, MonitorSeverity? severity,
        int page, int size, DashboardCard? filter = null) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<AlertPage>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var query = SecurityFilter(db, db.Set<MonitorIncident>().AsNoTracking().Where(x => history || x.ClosedUtc == null), filter);
        if (severity != null) query = query.Where(x => x.Severity == severity);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = "%" + search.Trim() + "%";
            query = query.Where(x => EF.Functions.ILike(x.DeviceName, pattern) || EF.Functions.ILike(x.MonitorName, pattern));
        }
        var count = await query.CountAsync();
        var ordered = history ? query.OrderByDescending(x => x.StartedUtc) :
            query.OrderByDescending(x => x.Severity).ThenByDescending(x => x.ChangedUtc);
        size = Math.Clamp(size, 1, 200);
        var items = await ordered.ThenBy(x => x.Id).Skip(Math.Max(0, page) * size).Take(size).ToListAsync();
        if (!history) await AddImpactAsync(db, items);
        return ServiceResult<AlertPage>.Ok(new(count, items));
    }, logger);

    public Task<ServiceResult<MonitorIncident>> IncidentAsync(Guid id) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<MonitorIncident>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var alert = await db.Set<MonitorIncident>().AsNoTracking().Include(x => x.Events.OrderByDescending(e => e.Id))
            .SingleOrDefaultAsync(x => x.Id == id);
        if (alert != null) await AddImpactAsync(db, [alert], details: true);
        return alert == null ? ServiceResult<MonitorIncident>.Fail(Conflict) : ServiceResult<MonitorIncident>.Ok(alert);
    }, logger);

    public Task<ServiceResult> UpdateAlertAsync(Guid id, AlertEventKind action, string? note = null) =>
        ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var actor = (await access.CurrentUserAsync()).Identity!.Name ?? "Administrator";
        var deviceId = await db.Set<MonitorIncident>().Where(a => a.Id == id).Select(a => a.DeviceId).SingleOrDefaultAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await AlertLifecycle.LockAsync(db, deviceId, default);
        var alert = await db.Set<MonitorIncident>().FindAsync(id);
        if (alert == null || alert.ClosedUtc != null && action != AlertEventKind.Note) return ServiceResult.Fail(Conflict);
        switch (action)
        {
            case AlertEventKind.BaselineAccepted:
                if (alert.FileHash == null || alert.FileHash != note || alert.BaselineAcceptedUtc != null ||
                    !await AlertLifecycle.Targets(db).AnyAsync(t => t.DeviceId == deviceId &&
                        t.MonitorId == alert.MonitorId && t.Revision == alert.Revision))
                    return ServiceResult.Fail(Conflict);
                alert.BaselineAcceptedUtc = DateTime.UtcNow;
                break;
            case AlertEventKind.Acknowledged when alert.AcknowledgedBy == null: alert.AcknowledgedBy = actor; break;
            case AlertEventKind.Muted when !alert.Muted: alert.Muted = true; break;
            case AlertEventKind.Unmuted when alert.Muted: alert.Muted = false; break;
            case AlertEventKind.Note when !string.IsNullOrWhiteSpace(note) && note.Length <= 2000: break;
            default: return ServiceResult.Fail("Monitoring.Invalid");
        }
        alert.Record(action, DateTime.UtcNow, action is AlertEventKind.Note or AlertEventKind.BaselineAccepted ? note!.Trim() : null, actor);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Ok();
    }, logger);

    public Task<ServiceResult<AlertConfiguration>> AlertConfigurationAsync() => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<AlertConfiguration>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        return ServiceResult<AlertConfiguration>.Ok(new(
            await db.Set<MonitorNotificationRule>().AsNoTracking().OrderBy(x => x.Name).ToListAsync(),
            await db.Set<MonitorMaintenance>().AsNoTracking().OrderBy(x => x.Name).ToListAsync(),
            await db.Set<MonitoringProtection>().AsNoTracking().SingleAsync(x => x.Id == 1)));
    }, logger);

    public Task<ServiceResult<AlertTargets>> TargetsAsync(int[] profiles, int[] devices, int[] groups, int[] recipients,
        int[] network, int[] services) =>
        ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<AlertTargets>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        return ServiceResult<AlertTargets>.Ok(new(
            await db.Set<MonitoringProfile>().Where(x => x.DirectCheckId == null && profiles.Contains(x.Id)).Select(x => new MonitoringOption(x.Id, x.Name)).ToListAsync(),
            await db.Devices.Where(x => devices.Contains(x.Id)).Select(x => new MonitoringOption(x.Id, x.Name)).ToListAsync(),
            await db.DeviceGroups.Where(x => groups.Contains(x.Id)).Select(x => new MonitoringOption(x.Id, x.Name)).ToListAsync(),
            await db.AppUserGroups.Where(x => recipients.Contains(x.Id)).Select(x => new MonitoringOption(x.Id, x.Name)).ToListAsync())
        {
            NetworkDevices = await db.Set<NetworkTarget>().Where(t => !t.IsService && network.Contains(t.Id))
                .Select(t => new MonitoringOption(t.Id, t.Name)).ToListAsync(),
            Services = await db.Set<NetworkTarget>().Where(t => t.IsService && services.Contains(t.Id))
                .Select(t => new MonitoringOption(t.Id, t.Name)).ToListAsync()
        });
    }, logger);

    public Task<ServiceResult> SaveAsync(MonitoringProtection input) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        if (input.Id != 1 || input.Occurrences is < 2 or > 100 ||
            input.WindowMinutes is < 1 or > 1440 || input.StableMinutes is < 1 or > 1440 ||
            input.EmailLimit is < 1 or > 10000 || input.EmailWindowMinutes is < 1 or > 1440)
            return ServiceResult.Fail("Monitoring.InvalidProtection");
        await using var db = await factory.CreateContextAsync();
        var row = await db.Set<MonitoringProtection>().SingleAsync(x => x.Id == 1);
        if (row.Revision != input.Revision) return ServiceResult.Fail(Conflict);
        db.Entry(row).CurrentValues.SetValues(input);
        row.Revision = Guid.NewGuid();
        return await CommitAsync(db, row, "Monitoring notification protection", AuditType.Update, row);
    }, logger, mapError: MapError);

    public Task<ServiceResult> SaveAsync(MonitorNotificationRule rule) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        if (!ValidText(rule.Name, null) || !(rule.Warning || rule.Critical) || !(rule.Opened || rule.Escalated || rule.Recovered) ||
            rule.RepeatMinutes is < 0 or > 43200 || !MonitoringScopes.Valid(rule) ||
            rule.Addresses.Length + rule.RecipientGroupIds.Length == 0 || !rule.Addresses.All(SmtpEmailTransport.ValidAddress))
            return ServiceResult.Fail("Monitoring.InvalidRule");
        await using var db = await factory.CreateContextAsync();
        if (!await MonitoringScopes.TargetsExistAsync(db, rule) ||
            await db.AppUserGroups.CountAsync(x => rule.RecipientGroupIds.Contains(x.Id)) != rule.RecipientGroupIds.Length)
            return ServiceResult.Fail("Monitoring.InvalidTargets");
        var row = rule.Id == 0 ? new MonitorNotificationRule() : await db.Set<MonitorNotificationRule>().FindAsync(rule.Id);
        if (row == null || row.Revision != rule.Revision) return ServiceResult.Fail(Conflict);
        db.Entry(row).CurrentValues.SetValues(rule);
        row.Name = rule.Name.Trim();
        // A newly enabled or revised rule must not notify on an earlier, still queued event.
        row.AfterEventId = await db.Set<MonitorEvent>().MaxAsync(e => (long?)e.Id) ?? 0;
        row.Revision = Guid.NewGuid();
        if (rule.Id == 0) db.Add(row);
        return await CommitAsync(db, row, row.Name, rule.Id == 0 ? AuditType.Create : AuditType.Update, rule);
    }, logger, mapError: MapError);

    public Task<ServiceResult> SaveAsync(MonitorMaintenance window) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        if (!ValidText(window.Name, null) || window.StartUtc.Kind != DateTimeKind.Utc || window.StartUtc == default ||
            !System.Enum.IsDefined(window.Repeat) || window.Minutes < 1 ||
            window.Minutes > (window.Repeat switch { MaintenanceRepeat.Daily => 1440, MaintenanceRepeat.Weekly => 10080, _ => 525600 }) ||
            !MonitoringScopes.Valid(window))
            return ServiceResult.Fail("Monitoring.InvalidWindow");
        await using var db = await factory.CreateContextAsync();
        if (!await MonitoringScopes.TargetsExistAsync(db, window))
            return ServiceResult.Fail("Monitoring.InvalidTargets");
        var row = window.Id == 0 ? new MonitorMaintenance() : await db.Set<MonitorMaintenance>().FindAsync(window.Id);
        if (row == null || row.Revision != window.Revision) return ServiceResult.Fail(Conflict);
        db.Entry(row).CurrentValues.SetValues(window);
        row.Name = window.Name.Trim();
        row.Revision = Guid.NewGuid();
        if (window.Id == 0) db.Add(row);
        return await CommitAsync(db, row, row.Name, window.Id == 0 ? AuditType.Create : AuditType.Update, window);
    }, logger, mapError: MapError);

    public Task<ServiceResult> DeleteAlertSettingAsync(bool window, int id, Guid revision) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        object? row = window ? await db.Set<MonitorMaintenance>().FindAsync(id) : await db.Set<MonitorNotificationRule>().FindAsync(id);
        if (row == null || (Guid)db.Entry(row).Property("Revision").CurrentValue! != revision) return ServiceResult.Fail(Conflict);
        var name = (string)db.Entry(row).Property("Name").CurrentValue!;
        db.Remove(row);
        return await CommitAsync(db, row, name, AuditType.Delete, new { id, name });
    }, logger, mapError: MapError);
}
