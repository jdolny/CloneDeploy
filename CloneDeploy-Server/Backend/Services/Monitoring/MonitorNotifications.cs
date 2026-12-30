using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed class MonitorNotifications(IEmailTransport transport, TimeProvider clock, ILogger<MonitorNotifications> logger)
{
    private static async Task<string[]> RecipientsAsync(CloneDeployDbContext db, MonitorNotificationRule rule, CancellationToken ct)
    {
        var members = rule.RecipientGroupIds.Length == 0 ? [] :
            await db.AppUserGroupMemberships.Where(x => rule.RecipientGroupIds.Contains(x.AppUserGroupId)
                && x.AppUser!.Email != null).Select(x => x.AppUser!.Email!).Distinct().ToArrayAsync(ct);
        return rule.Addresses.Concat(members).Where(SmtpEmailTransport.ValidAddress)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static async Task<bool> CanDeliverAsync(CloneDeployDbContext db, string address, int deviceId, CancellationToken ct)
    {
        if (deviceId < 0 || !await db.Set<DeviceAccessRule>().AnyAsync(ct)) return true;
        var users = await db.Users.Where(x => x.Email != null && x.Email.Trim().ToLower() == address.Trim().ToLower())
            .Select(x => x.Id).ToArrayAsync(ct);
        foreach (var user in users)
        {
            await using var recipient = await db.ForRecipientAsync(user, ct);
            if (recipient.Restricted && !await recipient.Devices.AnyAsync(d => d.Id == deviceId, ct)) return false;
        }
        return true;
    }

    private static bool Matches(MonitorNotificationRule rule, MonitorEvent ev) =>
        (ev.Severity == MonitorSeverity.Warning ? rule.Warning : rule.Critical) &&
        ev.Kind switch
        {
            AlertEventKind.Opened or AlertEventKind.MaintenanceEnded or AlertEventKind.Flapping or AlertEventKind.Stabilized => rule.Opened,
            AlertEventKind.Escalated => rule.Escalated,
            AlertEventKind.Recovered => rule.Recovered,
            _ => false
        };

    internal async Task EvaluateAsync(CloneDeployDbContext db, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var windows = await db.Set<MonitorMaintenance>().AsNoTracking().Where(w => w.Enabled).ToArrayAsync(ct);
        var targets = NetworkAssignments.All(db);
        // Compute the union of all active windows in SQL. Only changed incidents need a write or device lock.
        var current = windows.Where(w => w.Includes(now)).ToArray();
        var maintained = MonitoringScopes.MaintainedResources(db, current);
        var profilesInMaintenance = current.SelectMany(w => w.ProfileIds).Distinct().ToArray();
        var changes = await db.Set<MonitorIncident>().AsNoTracking().Where(a => a.ClosedUtc == null)
            .Select(a => new { a.Id, a.DeviceId, a.InMaintenance,
                Maintained = current.Length > 0 && maintained.Contains(a.DeviceId) ||
                    profilesInMaintenance.Length > 0 && targets.Any(t => t.DeviceId == a.DeviceId &&
                        t.MonitorId == a.MonitorId && profilesInMaintenance.Contains(t.ProfileId)),
                Assigned = targets.Any(t => t.DeviceId == a.DeviceId && t.MonitorId == a.MonitorId && t.Revision == a.Revision) })
            .Where(x => !x.Assigned || x.Maintained != x.InMaintenance).ToListAsync(ct);
        foreach (var row in changes)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await AlertLifecycle.LockAsync(db, row.DeviceId, ct);
            var alert = await db.Set<MonitorIncident>().SingleOrDefaultAsync(a => a.Id == row.Id && a.ClosedUtc == null, ct);
            if (alert != null)
            {
                if (!row.Assigned) await AlertLifecycle.RetireAsync(db, alert, now, ct);
                else
                {
                    alert.InMaintenance = row.Maintained;
                    if (!row.Maintained && !alert.Flapping) alert.Record(AlertEventKind.MaintenanceEnded, now, notify: true);
                    await db.SaveChangesAsync(ct);
                }
            }
            await tx.CommitAsync(ct);
            db.ChangeTracker.Clear();
        }

        await FlappingDetection.SettleAsync(db, now, ct);

        var events = await db.Set<MonitorEvent>().Where(e => e.Pending).Include(e => e.Incident)
            .OrderBy(e => e.Id).Take(200).ToListAsync(ct);
        if (events.Count == 0) return;
        var rules = await db.Set<MonitorNotificationRule>().AsNoTracking().Where(r => r.Enabled).OrderBy(r => r.Id).ToListAsync(ct);
        var unavailable = await NetworkAssignments.Unavailable(db, now).ToHashSetAsync(ct);
        unavailable.UnionWith((await NetworkDependencies.ReadAsync(db, now, ct)).Blocked);
        var subjects = events.Select(e => e.Incident.DeviceId).Distinct().ToArray();
        var resources = await MonitoringScopes.SubjectsAsync(db, subjects, ct);
        var suppressed = await DeviceAvailability.SuppressedAsync(db, now, subjects, ct);
        var queuedIds = events.Select(e => e.IncidentId).Distinct().ToArray();
        var assignments = (await (from a in db.Set<MonitorIncident>()
            where queuedIds.Contains(a.Id)
            join t in targets on new { a.DeviceId, a.MonitorId, a.Revision } equals new { t.DeviceId, t.MonitorId, t.Revision }
            select new { a.Id, t.ProfileId }).ToListAsync(ct)).ToLookup(x => x.Id, x => x.ProfileId);
        var recipients = new Dictionary<int, string[]>();
        foreach (var ev in events)
        {
            ev.Pending = false;
            var alert = ev.Incident;
            if (alert.Retired || alert.Muted || alert.InMaintenance || unavailable.Contains(alert.DeviceId) || suppressed.Contains((alert.DeviceId, alert.MonitorId)) || rules.Count == 0) continue;
            var profiles = assignments[alert.Id];
            if (!profiles.Any()) continue;
            var addresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rule in rules.Where(r => ev.Id > r.AfterEventId && Matches(r, ev) &&
                         (resources.Matches(r, alert.DeviceId) || r.ProfileIds.Intersect(profiles).Any())))
            {
                if (!recipients.TryGetValue(rule.Id, out var list))
                    recipients[rule.Id] = list = await RecipientsAsync(db, rule, ct);
                foreach (var address in list.Where(addresses.Add))
                    db.Add(new MonitorDelivery { EventId = ev.Id, Address = address, RuleId = rule.Id,
                        RuleRevision = rule.Revision, DueUtc = now });
            }
        }
        // Event consumption and queue creation commit together.
        await db.SaveChangesAsync(ct);
    }

    internal async Task DeliverAsync(CloneDeployDbContext db, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var settings = await db.Set<EmailServerSettings>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == 1 && s.Enabled, ct);
        if (settings == null) return;
        var ids = await db.Set<MonitorDelivery>().Where(d => d.DueUtc <= now).OrderBy(d => d.DueUtc)
            .ThenBy(d => d.Id).Select(d => d.Id).Take(100).ToArrayAsync(ct);
        if (ids.Length == 0) return;
        var limit = await MonitorMailLimit.LoadAsync(db, ids, now, ct);
        var blocked = (await NetworkDependencies.ReadAsync(db, now, ct)).Blocked;
        // An entire burst can arrive before the first SMTP pass. Drop queued
        // transitions superseded by the flap, including retries for earlier incidents.
        var batch = await db.Set<MonitorDelivery>().Where(d => ids.Contains(d.Id))
            .Select(d => new
            {
                d.Id, d.Event.Incident.DeviceId,
                Superseded = db.Set<MonitorIncident>().Any(a => a.DeviceId == d.Event.Incident.DeviceId &&
                    a.MonitorId == d.Event.Incident.MonitorId && a.Revision == d.Event.Incident.Revision &&
                    (a.Flapping && d.Event.Kind != AlertEventKind.Flapping || a.StabilizedUtc > d.Event.AtUtc))
            }).ToListAsync(ct);
        var subjects = batch.Select(d => d.DeviceId).Distinct().ToArray();
        var superseded = batch.Where(d => d.Superseded).Select(d => d.Id).ToHashSet();
        var suppressed = await DeviceAvailability.SuppressedAsync(db, now, subjects, ct);
        var resources = await MonitoringScopes.SubjectsAsync(db, subjects, ct);
        foreach (var id in ids)
        {
            db.ChangeTracker.Clear();
            var mail = await db.Set<MonitorDelivery>().Include(d => d.Event).ThenInclude(e => e.Incident)
                .SingleAsync(d => d.Id == id, ct);
            var ev = mail.Event;
            var alert = ev.Incident;
            var rule = await db.Set<MonitorNotificationRule>().SingleOrDefaultAsync(r => r.Id == mail.RuleId &&
                r.Enabled && r.Revision == mail.RuleRevision, ct);
            var at = clock.GetUtcNow().UtcDateTime;
            var resourceMatch = rule != null && resources.Matches(rule, alert.DeviceId);
            if (mail.Sending)
            {
                // An interrupted SMTP transaction may already have been accepted.
                alert.Record(AlertEventKind.Uncertain, at, mail.Address, deliveryAddress: mail.Address);
                limit.Count(mail.Address, at);
                db.Remove(mail);
            }
            else if (rule == null || superseded.Contains(id) || blocked.Contains(alert.DeviceId) || alert.Muted || alert.Retired || alert.InMaintenance ||
                alert.DeviceId < 0 && await NetworkAssignments.Unavailable(db, at).ContainsAsync(alert.DeviceId, ct) ||
                mail.Reminder > 0 && (alert.AcknowledgedBy != null || alert.ClosedUtc != null || alert.ChangedUtc > ev.AtUtc) ||
                await db.Set<MonitorEvent>().AnyAsync(e => e.IncidentId == alert.Id && e.Id > ev.Id &&
                    e.Kind == AlertEventKind.MaintenanceEnded, ct) ||
                !await NetworkAssignments.All(db).AnyAsync(t => t.DeviceId == alert.DeviceId && t.MonitorId == alert.MonitorId &&
                    t.Revision == alert.Revision && (resourceMatch || rule.ProfileIds.Contains(t.ProfileId)), ct) ||
                !await CanDeliverAsync(db, mail.Address, alert.DeviceId, ct) ||
                !(await RecipientsAsync(db, rule, ct)).Contains(mail.Address, StringComparer.OrdinalIgnoreCase) ||
                await AlertLifecycle.MaintenanceAsync(db, alert,
                    await db.Set<MonitorMaintenance>().Where(w => w.Enabled).ToArrayAsync(ct), at, ct))
                db.Remove(mail);
            else if (suppressed.Contains((alert.DeviceId, alert.MonitorId)))
            {
                if (mail.Reminder > 0) mail.DueUtc = at.AddMinutes(1);
                else db.Remove(mail);
            }
            else if (limit.Remaining(mail.Address, at) <= 0)
            {
                alert.Record(AlertEventKind.FloodSuppressed, at, $"{rule.Name} / {mail.Address}");
                db.Remove(mail);
            }
            else
            {
                mail.Sending = true;
                await db.SaveChangesAsync(ct);
                var kind = mail.Reminder > 0 ? AlertEventKind.Reminder : ev.Kind;
                var status = kind == AlertEventKind.MaintenanceEnded ? "Still active after maintenance" : kind.ToString();
                var subject = $"[CloneDeploy] {status} - {ev.Severity} - {alert.DeviceName} - {alert.MonitorName}"
                    .Replace('\r', ' ').Replace('\n', ' ');
                var value = ev.Value is double reading ? $" ({alert.FormatValue(reading)})" : "";
                var body = $"{alert.DeviceName} / {alert.MonitorName}{value}\n{status} / {ev.Severity}\n" +
                    $"Started {MonitoringTime.Timestamp(alert.StartedUtc)}\nEvent {MonitoringTime.Timestamp(ev.AtUtc)}\nRule {rule.Name}\nAlert {alert.Id}";
                if (!string.IsNullOrEmpty(ev.Detail)) body += "\n" + MonitoringTime.Detail(ev);
                if (limit.Remaining(mail.Address, at) == 1)
                    body += "\nMonitoring email limit reached. Check Monitoring > Alerts for further changes.";
                EmailSendOutcome outcome;
                try
                {
                    outcome = await transport.SendAsync(settings, mail.Address, subject, body,
                        $"monitor-{mail.Id}-{mail.Reminder}", ct);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Unknown SMTP outcome for monitoring delivery {Id}", id);
                    outcome = EmailSendOutcome.Uncertain;
                }
                mail.Sending = false;
                var result = outcome switch { EmailSendOutcome.Accepted => AlertEventKind.Sent,
                    EmailSendOutcome.Rejected => AlertEventKind.Rejected, _ => AlertEventKind.Uncertain };
                var finished = clock.GetUtcNow().UtcDateTime;
                var counted = outcome != EmailSendOutcome.Rejected;
                alert.Record(result, finished, $"{rule.Name} / {mail.Address} / {status}", deliveryAddress: counted ? mail.Address : null);
                if (counted) limit.Count(mail.Address, finished);
                if (outcome == EmailSendOutcome.Rejected && ++mail.Attempts < 3)
                    mail.DueUtc = at.AddMinutes(mail.Attempts * 5);
                else if (outcome == EmailSendOutcome.Accepted && rule.RepeatMinutes > 0 && alert.ClosedUtc == null &&
                    ev.Kind is not (AlertEventKind.Flapping or AlertEventKind.Stabilized) &&
                    alert.AcknowledgedBy == null && alert.ChangedUtc <= ev.AtUtc)
                {
                    mail.Reminder++;
                    mail.Attempts = 0;
                    mail.DueUtc = at.AddMinutes(rule.RepeatMinutes);
                }
                else db.Remove(mail);
            }
            await db.SaveChangesAsync(ct);
        }
    }
}

public sealed class MonitorMailWorker(IServiceScopeFactory scopes, ILogger<MonitorMailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await using var db = await scope.ServiceProvider.GetRequiredService<ICloneDeployDbFactory>().CreateContextAsync();
                await db.Database.OpenConnectionAsync(ct);
                if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock(68334, 0) AS \"Value\"").SingleAsync(ct)) continue;
                try { await scope.ServiceProvider.GetRequiredService<MonitorNotifications>().DeliverAsync(db, ct); }
                finally { await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_unlock(68334, 0)", CancellationToken.None); }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { logger.LogError(ex, "Monitoring email delivery failed"); }
        }
    }
}
