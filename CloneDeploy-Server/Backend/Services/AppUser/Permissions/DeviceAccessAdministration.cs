using System.Security.Claims;
using System.Text.Json;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed record AccessChoice(int Id, string Name);
public sealed record AccessEditor(DeviceAccessRule Rule, bool Enabled, AccessChoice[] Groups, string[] Inherited, bool Administrator);
public sealed record AccessPreview(int Count, string Reason, string[] Names);

public sealed class DeviceAccessAdministration(IDbContextFactory<CloneDeployDbContext> factory,
    AuthenticationStateProvider authentication, IAuthorizationService authorization)
{
    private async Task<ClaimsPrincipal> AdministratorAsync()
    {
        var actor = (await authentication.GetAuthenticationStateAsync()).User;
        if (!(await authorization.AuthorizeAsync(actor, Constants.Permissions.AdminOnly)).Succeeded)
            throw new UnauthorizedAccessException();
        return actor;
    }

    private static IQueryable<DeviceAccessRule> Owned(CloneDeployDbContext db, int? user, int? group)
    {
        if (user.HasValue == group.HasValue) throw new ArgumentException("Select one user or group.");
        return db.Set<DeviceAccessRule>().Where(x => x.AppUserId == user && x.AppUserGroupId == group);
    }

    public async Task<AccessEditor> LoadAsync(int? user, int? group)
    {
        await AdministratorAsync();
        await using var db = await factory.CreateDbContextAsync();
        var rule = await Owned(db, user, group).AsNoTracking().SingleOrDefaultAsync();
        var enabled = rule != null;
        rule ??= new() { AppUserId = user, AppUserGroupId = group };
        var groups = await db.DeviceGroups.OrderByDescending(x => x.Type == DeviceGroupType.AllDevices).ThenBy(x => x.Name)
            .Select(x => new AccessChoice(x.Id, x.Name + (x.Type == DeviceGroupType.Dynamic ? " (dynamic)" : ""))).ToArrayAsync();
        var access = user is int id ? await DirectoryApplicationAccess.ForUserAsync(db, id) : null;
        var inherited = access?.GroupIds ?? [];
        var sources = await db.AppUserGroups.Where(x => inherited.Contains(x.Id) &&
            db.Set<DeviceAccessRule>().Any(r => r.AppUserGroupId == x.Id)).Select(x => x.Name).ToArrayAsync();
        return new(rule, enabled, groups, sources, access?.Administrator ??
            await db.AppUserGroups.AnyAsync(g => g.Id == group && g.GrantAdministrator));
    }

    public async Task<AccessPreview> PreviewAsync(DeviceAccessRule draft, bool enabled)
    {
        await AdministratorAsync();
        await using var db = await factory.CreateDbContextAsync();
        var rules = new List<DeviceAccessRule>();
        if (draft.AppUserId is int id)
        {
            var access = await DirectoryApplicationAccess.ForUserAsync(db, id);
            if (!access.Allowed) return new(0, "Application access denied.", []);
            if (access.Administrator) return new(await db.Devices.CountAsync(), "Administrators have unrestricted access.", []);
            rules = await db.Set<DeviceAccessRule>().Where(x => x.AppUserGroupId.HasValue &&
                access.GroupIds.Contains(x.AppUserGroupId.Value)).ToListAsync();
        }
        if (enabled) rules.Add(draft);
        await using var preview = await factory.CreateDbContextAsync();
        preview.Scope = await DeviceScope.CombineAsync(db, rules, default);
        return new(await preview.Devices.CountAsync(), preview.Scope?.Reason ?? "No active restrictions.",
            await preview.Devices.OrderBy(x => x.Name).Take(10).Select(d => d.Name).ToArrayAsync());
    }

    public async Task<string?> SaveAsync(DeviceAccessRule draft, bool enabled)
    {
        var actor = await AdministratorAsync();
        await using var db = await factory.CreateDbContextAsync();
        var existing = await Owned(db, draft.AppUserId, draft.AppUserGroupId).SingleOrDefaultAsync();
        const string conflict = "Device access changed. Reload the page before saving.";
        if ((existing?.Revision ?? Guid.Empty) != draft.Revision) return conflict;
        var name = draft.AppUserId is int id
            ? await db.Users.Where(x => x.Id == id).Select(x => x.UserName).SingleAsync()
            : await db.AppUserGroups.Where(x => x.Id == draft.AppUserGroupId).Select(x => x.Name).SingleAsync();
        var before = JsonSerializer.SerializeToElement(existing);
        if (enabled)
        {
            var groups = draft.IncludedGroups.Union(draft.ExcludedGroups).ToArray();
            if (await db.DeviceGroups.CountAsync(g => groups.Contains(g.Id)) != groups.Length)
                return "Remove unavailable groups before saving.";
            var rule = existing ?? new() { AppUserId = draft.AppUserId, AppUserGroupId = draft.AppUserGroupId };
            rule.IncludedGroups = draft.IncludedGroups.Distinct().ToArray();
            rule.ExcludedGroups = draft.ExcludedGroups.Distinct().ToArray();
            rule.Revision = Guid.NewGuid();
            if (existing == null) db.Add(rule);
            existing = rule;
        }
        else if (existing != null) db.Remove(existing);
        else return null;
        db.AuditLogs.Add(new AuditLog
        {
            AppUserId = int.Parse(actor.FindFirstValue(ClaimTypes.NameIdentifier)!), UserName = actor.Identity?.Name ?? "",
            AuditType = AuditType.Update, ObjectType = draft.AppUserId.HasValue ? nameof(AppUser) : nameof(AppUserGroup),
            ObjectId = (draft.AppUserId ?? draft.AppUserGroupId)!.Value, ObjectName = name ?? "",
            ObjectJson = JsonSerializer.Serialize(new { DeviceAccess = new { Before = before, After = enabled ? existing : null } })
        });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return conflict; }
        catch (DbUpdateException e) when (e.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return conflict; }
        return null;
    }
}
