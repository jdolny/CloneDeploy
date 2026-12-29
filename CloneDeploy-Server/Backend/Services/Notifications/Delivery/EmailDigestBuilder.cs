using System.Text;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;
namespace CloneDeploy_Server.Backend.Services;

public sealed record EmailDigestContent(string Subject, string Body, int AttentionCount);
public sealed partial class EmailDigestBuilder(ICloneDeployDbFactory factory, AppUserPermissionService permissions, ServerUrlSettingsStore urls)
{
    public required ServerUpdateChecker Updates { private get; init; }
    public CertificateExpiryNotices? Certificates { private get; init; }
    public ProfessionalSupport? Support { private get; init; }

    internal static int AppendSupportNotice(StringBuilder body, ProfessionalSupportStatus? status, bool admin, DateTime now, string link)
    {
        if (!admin || status?.ExpirationNotice(DateOnly.FromDateTime(now)) is not { } notice) return 0;
        body.AppendLine().AppendLine(notice)
            .AppendLine($"Last verified: {status.VerifiedAt:MM-dd-yyyy HH:mm} UTC (cached coverage).")
            .AppendLine("Review coverage and contact support: " + link);
        if (status.Error is not null) body.AppendLine(status.Error);
        return 1;
    }

    public async Task<EmailDigestContent?> BuildAsync(UserEmailSubscription subscription, bool weekly, DateTime now, CancellationToken ct, DateTime? alertUntil = null)
    {
        await using var lookup = await factory.CreateContextAsync();
        await using var db = await lookup.ForRecipientAsync(subscription.AppUserId, ct);
        var user = await db.AppUsers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == subscription.AppUserId, ct);
        if (user is null || user.LockoutEnd > now) return null;
        var access = await permissions.GetDirectoryAccessAsync(user.Id);
        if (access.Managed && !access.Allowed) return null;
        var rights = await permissions.GetEffectivePermissionsAsync(user.Id);
        if (!rights.HasData) return null;
        var admin = access.Allowed && access.Administrator;
        bool Can(string permission) => admin || rights.Data.Selected.Contains(permission);
        var url = await urls.RequireAsync(ct);
        string Link(string path) => url.TrimEnd('/') + "/" + path.TrimStart('/');
        var since = now.AddDays(weekly ? -7 : -1);
        var body = new StringBuilder($"CloneDeploy {(weekly ? "weekly summary" : "daily attention report")}\n");
        var attention = 0;
        if (admin && (subscription.ThreatDigest || alertUntil != null) &&
            await db.ScheduledTasks.AnyAsync(x => x.Id == ScheduledTaskType.ThreatIntelligence && x.IsEnabled, ct))
        {
            var feed = await Scheduler.ThreatSnapshot.ReadAsync(db, ct);
            if (feed != null)
            {
                var board = await ThreatIntelligenceService.ProjectAsync(db, feed, now, ct);
                var items = board.Threats.Where(t => alertUntil is { } until
                    ? t.AlertDue(subscription.UrgentThreatsSinceUtc, until) : t.InDigest(since)).ToList();
                if (items.Count > 0)
                {
                    var text = new StringBuilder($"Threat intelligence — {items.Count} items requiring review.\n");
                    foreach (var item in items.Take(10))
                        text.AppendLine($"{item.Priority} · {item.Id} · {item.Product} · {string.Join(", ", item.Reasons)}");
                    text.AppendLine(Link("security/threats?scope=all"));
                    if (alertUntil != null) return new("CloneDeploy urgent threats", text.ToString(), items.Count);
                    body.AppendLine().Append(text);
                    attention += items.Count;
                }
            }
        }
        if (alertUntil != null) return null;
        if (admin && subscription.MajorNewsDigest &&
            await db.ScheduledTasks.AnyAsync(x => x.Id == ScheduledTaskType.SecurityNews && x.IsEnabled, ct))
        {
            var options = await Scheduler.NewsSnapshot.OptionsAsync(db, ct);
            var news = await Scheduler.NewsSnapshot.ReadAsync(db, ct);
            news.Trim(options, now);
            var acknowledged = await db.ThreatPreferences.Where(x => x.Id.StartsWith("news:")).Select(x => x.Id).ToListAsync(ct);
            var major = news.Stories.Where(s => s.MajorSince > since && s.MajorSince <= now && !acknowledged.Contains("news:" + s.Id))
                .OrderByDescending(s => s.MajorSince).ToList();
            if (major.Count > 0)
            {
                body.AppendLine().AppendLine($"Emerging threats — {major.Count} new major announcements");
                foreach (var story in major.Take(5))
                    body.AppendLine($"{story.Articles[0].Source} · {story.Articles[0].Title}");
                body.AppendLine(Link("security/threats?view=emerging"));
                attention += major.Count;
            }
        }
        if (subscription.Vulnerabilities && admin &&
            await db.ScheduledTasks.AnyAsync(x => x.Id == ScheduledTaskType.VulnerabilityUpdate && x.IsEnabled, ct))
        {
            var runs = await db.VulnerabilityHistory.AsNoTracking().Where(x => x.ConfidenceEvaluated && x.EvaluatedUtc > since && x.EvaluatedUtc <= now)
                .OrderByDescending(x => x.Id).ToListAsync(ct);
            if (runs.FirstOrDefault() is { } latest)
            {
                // Exceptions can change after the most recent scheduled snapshot.
                var report = await VulnerabilityReport.ReadAsync(db, null, false, now, digest: true);
                var detected = report.DetectedRows.Where(r => r.DirectCount > 0).ToList();
                var active = detected.SelectMany(r => r.Findings).Where(f => f.HighConfidence).Select(f => f.Id).ToHashSet();
                var devices = detected.SelectMany(r => r.Devices).Select(x => x.DeviceId).Distinct().Count();
                var added = runs.SelectMany(x => x.NewPriority).Intersect(latest.Priority).Where(active.Contains).Order().ToList();
                if (added.Count > 0 || weekly && active.Count > 0)
                {
                    attention += weekly ? active.Count : added.Count;
                    body.AppendLine().AppendLine($"Software vulnerabilities — {active.Count} CVEs across {devices} devices.")
                        .AppendLine($"New high, critical or known exploited CVEs: {added.Count}");
                    if (added.Count > 0) body.AppendLine(string.Join(", ", added.Take(10)) + (added.Count > 10 ? " …" : ""));
                    body.AppendLine(Link("reports/vulnerabilities"));
                }
            }
        }
        if (subscription.Security && admin)
            attention += await AppendSecurityAsync(db, body, since, now, ct);
        if (subscription.Security && admin && Certificates is not null)
        {
            var notices = await Certificates.ReadAsync(db, now, ct: ct);
            foreach (var notice in notices)
            {
                attention++;
                body.AppendLine().AppendLine(notice.Name + ": " + (notice.ExpiresUtc is null
                    ? "Unable to read certificate expiration. Check the configured credential."
                    : $"{(notice.Expired ? "Expired" : "Expires")} {notice.ExpiresUtc:yyyy-MM-dd HH:mm} UTC."));
                body.AppendLine(notice.Key == "EntraCertificate"
                    ? "Upload and activate a replacement credential in Entra and CloneDeploy."
                    : notice.Key == "ExternalHttpsCertificate"
                        ? "Renew through your certificate provider and apply it to the server HTTPS configuration."
                        : "Review and renew the certificate. Main server HTTPS renewal requires a server restart.");
                body.AppendLine(Link(notice.Href));
            }
        }
        if (subscription.HelpDesk)
            attention += await AppendHelpDeskAsync(db, body, new HelpDeskService.Access(user.Id,
                Can(Constants.Permissions.HelpDeskViewAll), Can(Constants.Permissions.HelpDeskViewAssigned),
                Can(Constants.Permissions.HelpDeskViewUnassigned), false), now, url, ct);
        async Task Section(string title, string path, IQueryable<string> names)
        {
            var count = await names.CountAsync(ct);
            if (count == 0) return;
            attention += count;
            body.AppendLine().AppendLine($"{title}: {count:N0}");
            foreach (var name in await names.OrderBy(x => x).Take(10).ToListAsync(ct)) body.AppendLine("  - " + name.Replace('\r', ' ').Replace('\n', ' '));
            if (count > 10) body.AppendLine($"  ... and {count - 10:N0} more");
            body.AppendLine(Link(path));
        }
        if (subscription.Approvals && Can(Constants.Permissions.DeviceApprove))
        {
            await Section("Devices awaiting enrollment approval", "/devices/approval-and-reset", db.AgentProvisioningRequests.Where(x => x.State == AgentProvisioningState.PendingApproval).Select(x => x.DeviceName));
            await Section("Devices awaiting reset approval", "/devices/approval-and-reset", db.AgentProvisioningRequests.Where(x => x.State == AgentProvisioningState.PendingReset).Select(x => x.DeviceName));
        }
        if (subscription.Imaging && admin)
            await Section("Failed imaging tasks", "/tasks/imaging", db.ActiveImagingTasks.Where(x => x.Status == ImagingStatus.Failed && x.LastUpdatedAtUtc >= since && x.LastUpdatedAtUtc <= now).Select(x => x.Device == null ? "Deleted device" : x.Device.Name));
        if (subscription.Actions && admin)
            await Section("Failed action runs", "/tasks/deployments", db.DeviceTasks.Where(x => x.Status == DeviceTaskStatus.Failed && x.FinishedAtUtc >= since && x.FinishedAtUtc <= now).Select(x => x.DeviceName + " / " + x.Deployment.ActionName));
        if (subscription.Policies && Can(Constants.Permissions.PolicyView) && Can(Constants.Permissions.DeviceView))
            await Section("Failed policy runs", "/reports/user", from run in db.Set<AgentPolicyRun>() join device in db.Devices on run.DeviceId equals device.Id
                join policy in db.Policies on run.PolicyId equals policy.Id where run.Result == 1 && run.FinishedAtUtc >= since && run.FinishedAtUtc <= now select device.Name + " / " + policy.Name);
        if (subscription.DirectorySync && admin)
            await Section("Failed directory sync jobs", "/administration/server/scheduler", db.Set<ScheduledTaskExecution>().Where(x => x.TaskId == ScheduledTaskType.DirectorySync
                && (x.Status == ScheduledTaskStatus.Failed || x.Status == ScheduledTaskStatus.Interrupted) && x.FinishedAtUtc >= since && x.FinishedAtUtc <= now).Select(x => x.TargetName ?? "Directory sync"));
        if (weekly && subscription.DeviceWarnings && Can(Constants.Permissions.DeviceView))
        {
            var devices = db.Devices.Where(x => x.ArchivedAtUtc == null && x.ProvisionStatus != DeviceProvisionStatus.Archived);
            body.AppendLine().AppendLine("Device warnings and fleet summary").AppendLine("===============================");
            body.AppendLine().AppendLine($"Current fleet: {await devices.CountAsync(ct):N0} non-archived devices");
            await Section("Low disk space (10 GiB or 10% free or less)", "/reports/devices", devices.Where(x => x.LogicalVolumes.Any(v => v.SizeGB > 0 && v.FreeSpaceGB >= 0 && v.FreeSpaceGB <= v.SizeGB && v.FreeSpacePercent >= 0 && v.FreeSpacePercent <= 100 && (v.FreeSpaceGB <= 10 || v.FreeSpacePercent <= 10))).Select(x => x.Name));
            var warnings = new[] { "pred fail", "degraded", "error", "nonrecover", "stressed", "failed", "failing" };
            await Section("Reported disk warnings", "/reports/devices", devices.Where(x => x.HardDrives.Any(d => d.Status != null && warnings.Contains(d.Status.Trim().ToLower()))).Select(x => x.Name));
            await Section("Never enrolled", "/reports/devices", devices.Where(x => x.ProvisionedAtUtc == null).Select(x => x.Name));
            await Section("Stale or missing check-ins (over 30 days)", "/reports/devices", devices.Where(x => x.ProvisionedAtUtc != null && (x.LastCheckinAtUtc == null || x.LastCheckinAtUtc < now.AddDays(-30))).Select(x => x.Name));
            await Section("Stale or missing inventory (over 30 days)", "/reports/devices", devices.Where(x => x.ProvisionedAtUtc != null && (x.LastInventoryAtUtc == null || x.LastInventoryAtUtc < now.AddDays(-30))).Select(x => x.Name));
        }
        if (weekly && subscription.DeviceWarnings && Can(Constants.Permissions.DeviceView))
        {
            ct.ThrowIfCancellationRequested();
            var canViewUpdates = Can(Constants.Permissions.ReportWindowsUpdates);
            var health = await DashboardServerHealthQueries.ReadAsync(db, canViewUpdates);
            ct.ThrowIfCancellationRequested();
            var certificates = await DashboardCertificateQueries.ReadAsync(db, now);
            ct.ThrowIfCancellationRequested();
            attention += ManagedServerHealthDigest.Append(body, health, certificates, canViewUpdates, now, Link("/dashboard"));
        }
        if (subscription.ServerUpdates && admin)
        {
            var update = await Updates.CheckAsync().WaitAsync(ct);
            if (update.Error is null && update.UpdateAvailable)
            {
                attention++;
                body.AppendLine().AppendLine($"CloneDeploy server update available: {update.LatestVersion}")
                    .AppendLine($"Installed version: {update.InstalledVersion}")
                    .AppendLine("View release and downloads: " + ServerUpdateChecker.ReleasePage);
            }
        }
        attention += AppendSupportNotice(body, Support?.Status, admin, now, Link("/administration/server/support"));
        if (attention == 0) body.AppendLine("No items need attention in your selected, permitted categories.");
        body.AppendLine().AppendLine("Manage subscriptions: " + Link($"/users/manage/{subscription.AppUserId}/options"));
        return new($"CloneDeploy {(weekly ? "weekly summary" : "daily attention")} — {now:yyyy-MM-dd}", body.ToString(), attention);
    }
}
