using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed record RemediationChoice(Guid Id, string Name);
public sealed record RemediationPlan(Guid Revision, Guid? Action, bool Automatic, List<RemediationChoice> Choices, bool Current);

public sealed partial class MonitoringAdministration
{
    public async Task<bool> CanRemediateAsync() => await CanEditAsync() &&
        await access.AllowedAsync(Constants.Permissions.DeviceView) &&
        await access.AllowedAsync(Constants.Permissions.DeviceDeployActions);

    public Task<ServiceResult<RemediationPlan>> RemediationAsync(int deviceId, int monitorId, Guid revision) =>
        ServiceOperations.RunAsync(async () =>
    {
        if (!await CanRemediateAsync()) return ServiceResult<RemediationPlan>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var device = await Remediation.DeviceAsync(db, deviceId, monitorId, revision);
        if (device == null) return ServiceResult<RemediationPlan>.Fail(Conflict);
        var plan = await db.Set<DeviceRemediation>().FindAsync(deviceId, monitorId);
        var choices = await Remediation.Scripts(db, device).OrderBy(s => s.Name)
            .Select(s => new RemediationChoice(s.Guid, s.Name)).ToListAsync();
        var current = plan == null || plan.MonitorRevision == revision && plan.DeviceGuid == device.Guid &&
            (await Remediation.ScriptAsync(db, device, plan.ActionGuid))?.Hash == plan.ContentHash;
        return ServiceResult<RemediationPlan>.Ok(new(plan?.Revision ?? Guid.Empty, plan?.ActionGuid, plan?.Automatic ?? false, choices, current));
    }, logger);

    public Task<ServiceResult> SaveRemediationAsync(int deviceId, int monitorId, Guid revision, Guid expected, Guid? script, bool automatic) =>
        ServiceOperations.RunAsync(async () =>
    {
        if (!await CanRemediateAsync()) return ServiceResult.Fail(Forbidden);
        var user = await access.CurrentUserAsync();
        var userId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var db = await factory.CreateContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await AlertLifecycle.LockAsync(db, deviceId, default);
        var device = await Remediation.DeviceAsync(db, deviceId, monitorId, revision);
        var plan = await db.Set<DeviceRemediation>().FindAsync(deviceId, monitorId);
        if (device == null || (plan?.Revision ?? Guid.Empty) != expected) return ServiceResult.Fail(Conflict);
        if (script is { } guid)
        {
            var action = await Remediation.ScriptAsync(db, device, guid);
            if (action == null) return ServiceResult.Fail(Conflict);
            if (plan == null)
            {
                plan = new DeviceRemediation { DeviceId = deviceId, MonitorId = monitorId, ContentHash = action.Hash };
                db.Add(plan);
            }
            plan.Revision = Guid.NewGuid();
            plan.ApprovedById = userId;
            plan.DeviceGuid = device.Guid;
            plan.MonitorRevision = revision;
            plan.ContentHash = action.Hash;
            plan.ActionGuid = guid;
            plan.Automatic = automatic;
        }
        else if (plan != null) db.Remove(plan);
        db.AuditLogs.Add(new AuditLog { AppUserId = userId, UserName = user.Identity!.Name ?? userId.ToString(),
            AuditType = script == null ? AuditType.Delete : AuditType.Update, ObjectType = nameof(DeviceRemediation),
            ObjectName = device.Name, ObjectJson = JsonSerializer.Serialize(new { deviceId, monitorId, script, automatic }) });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Ok();
    }, logger);

    public Task<ServiceResult> RunRemediationAsync(Guid incident, Guid expected) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanRemediateAsync()) return ServiceResult.Fail(Forbidden);
        var user = await access.CurrentUserAsync();
        await using var db = await factory.CreateContextAsync();
        return await Remediation.RunAsync(db, incident, expected, user, null, default)
            ? ServiceResult.Ok() : ServiceResult.Fail("Monitoring.RemediationUnavailable");
    }, logger);
}

internal static class Remediation
{
    internal static Task<Device?> DeviceAsync(CloneDeployDbContext db, int deviceId, int monitorId, Guid revision) =>
        db.Devices.AsNoTracking().SingleOrDefaultAsync(d => d.Id == deviceId && d.ArchivedAtUtc == null &&
            d.ProvisionStatus == DeviceProvisionStatus.Provisioned && AlertLifecycle.Targets(db).Any(t =>
                t.DeviceId == deviceId && t.MonitorId == monitorId && t.Revision == revision));

    internal static IQueryable<ScriptAction> Scripts(CloneDeployDbContext db, Device device)
    {
        var windows = device.AgentPlatform == AgentPlatform.Windows;
        return db.ScriptActions.AsNoTracking().Where(s => !s.IsCondition && !s.IsMonitoring && !s.AddInventoryCollection &&
            s.ActionReference!.ArchivedAtUtc == null && (windows
                ? s.ScriptType == ActionScriptType.Batch || s.ScriptType == ActionScriptType.Powershell || s.ScriptType == ActionScriptType.Powershell7
                : s.ManagedCredentialId == null && (s.ScriptType == ActionScriptType.Bash || s.ScriptType == ActionScriptType.Zsh)));
    }

    internal sealed record Script(string Name, string Json, string Hash);
    internal static async Task<Script?> ScriptAsync(CloneDeployDbContext db, Device device, Guid id)
    {
        if (!await Scripts(db, device).AnyAsync(s => s.Guid == id)) return null;
        var (action, error) = await PolicyCompiler.CompileStandaloneAsync(db, id);
        if (error != null || action?.Type != ActionType.Script) return null;
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(action))).ToLowerInvariant();
        return new(action.Name, JsonSerializer.Serialize(new { SchemaVersion = 1, Action = action }), hash);
    }

    internal static async Task ProcessAsync(ICloneDeployDbFactory factory, IAuthorizationService authorization, CancellationToken ct)
    {
        await using var db = await factory.CreateContextAsync();
        var pending = await db.Set<MonitorIncident>().Where(i => i.PendingRemediation != null)
            .OrderBy(i => i.StartedUtc).Take(32).Select(i => new { i.Id, i.PendingRemediation }).ToListAsync(ct);
        foreach (var item in pending)
        {
            await RunAsync(db, item.Id, item.PendingRemediation!.Value, null, authorization, ct);
            db.ChangeTracker.Clear();
        }
    }

    internal static async Task<bool> RunAsync(CloneDeployDbContext db, Guid id, Guid expected, ClaimsPrincipal? actor,
        IAuthorizationService? authorization, CancellationToken ct)
    {
        var automatic = actor == null;
        var deviceId = await db.Set<MonitorIncident>().Where(i => i.Id == id).Select(i => i.DeviceId).SingleOrDefaultAsync(ct);
        if (deviceId <= 0) return false;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AlertLifecycle.LockAsync(db, deviceId, ct);
        var incident = await db.Set<MonitorIncident>().SingleAsync(i => i.Id == id, ct);
        if (automatic && incident.PendingRemediation != expected) return false;
        var plan = await db.Set<DeviceRemediation>().FindAsync([deviceId, incident.MonitorId], ct);
        var now = DateTime.UtcNow;
        async Task<bool> Skip()
        {
            if (automatic)
            {
                incident.PendingRemediation = null;
                incident.Record(AlertEventKind.RemediationSkipped, now);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            return false;
        }
        if (incident.ClosedUtc != null || plan == null || plan.Revision != expected || plan.MonitorRevision != incident.Revision)
            return await Skip();
        var device = await DeviceAsync(db, deviceId, plan.MonitorId, plan.MonitorRevision);
        if (device == null || device.Guid != plan.DeviceGuid) return await Skip();
        if (automatic)
        {
            if (!plan.Automatic || incident.InMaintenance || incident.StartedUtc < now.AddMinutes(-15) ||
                await AlertLifecycle.MaintenanceAsync(db, incident, await db.Set<MonitorMaintenance>().Where(w => w.Enabled).ToListAsync(ct), now, ct) ||
                (await NetworkDependencies.ReadAsync(db, now, ct)).Blocked.Contains(deviceId)) return await Skip();
            var user = await db.AppUsers.AsNoTracking().SingleOrDefaultAsync(u => u.Id == plan.ApprovedById, ct);
            if (user?.UserName == null || user.LockoutEnd > DateTimeOffset.UtcNow) return await Skip();
            actor = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.UserName)], "Remediation"));
            foreach (var permission in new[] { Constants.Permissions.MonitoringView, Constants.Permissions.MonitoringEdit,
                         Constants.Permissions.DeviceView, Constants.Permissions.DeviceDeployActions })
                if (!(await authorization!.AuthorizeAsync(actor, permission)).Succeeded) return await Skip();
        }
        var action = await ScriptAsync(db, device, plan.ActionGuid);
        if (action == null || action.Hash != plan.ContentHash) return await Skip();
        await DeviceTaskQueue.LockAsync(db, ct);
        if (await db.DeviceTasks.AnyAsync(t => t.DeviceId == deviceId && t.Deployment.ActionGuid == plan.ActionGuid &&
            t.Deployment.ExpiresAtUtc > now && (t.Status == DeviceTaskStatus.Queued || t.Status == DeviceTaskStatus.Offered ||
                t.Status == DeviceTaskStatus.Running), ct)) return await Skip();
        var userId = int.Parse(actor!.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var name = actor!.Identity!.Name ?? userId.ToString();
        var deployment = new ActionDeployment
        {
            Id = Guid.NewGuid(), ActionGuid = plan.ActionGuid, ActionName = action.Name, ActionJson = action.Json,
            ContentHash = action.Hash, TargetsJson = JsonSerializer.Serialize(new { DeviceIds = new[] { deviceId }, Incident = id, automatic }),
            Timing = DeviceTaskTiming.Now, Source = DeviceTaskSource.Administrator, RequestedByUserId = userId, RequestedBy = name,
            CreatedAtUtc = now, ExpiresAtUtc = now.AddDays(1),
            Tasks = [new DeviceTask { Id = Guid.NewGuid(), DeviceId = deviceId, DeviceGuid = device.Guid, DeviceName = device.Name,
                Status = DeviceTaskStatus.Queued }]
        };
        db.ActionDeployments.Add(deployment);
        db.AuditLogs.Add(new AuditLog { AppUserId = userId, UserName = name, AuditType = AuditType.Create,
            ObjectType = nameof(ActionDeployment), ObjectName = deployment.Id.ToString(), ObjectJson = deployment.TargetsJson });
        incident.PendingRemediation = null;
        incident.Record(AlertEventKind.RemediationQueued, now, $"{action.Name} ({(automatic ? "automatic" : "manual")}) {deployment.Id}", name);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
