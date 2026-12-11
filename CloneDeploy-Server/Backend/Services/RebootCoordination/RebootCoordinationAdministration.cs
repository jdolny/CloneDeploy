using System.Security.Claims;
using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed record RebootCoordinationDeviceDto(int Id, string Name, bool Eligible, int? GroupId);

public sealed class RebootCoordinationAdministration(ICloneDeployDbFactory factory, SharedResourceAccess access)
{
    public async Task<ServiceResult<List<RebootCoordinationGroup>>> GetAsync(string? search = null)
    {
        if (!await access.AllowedAsync(Constants.Permissions.RebootCoordinationView))
            return ServiceResult<List<RebootCoordinationGroup>>.Fail("SharedResource.Forbidden");
        await using var db = await factory.CreateContextAsync();
        var query = db.Set<RebootCoordinationGroup>().AsNoTracking().Include(x => x.Members).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = "%" + search.Trim() + "%";
            query = query.Where(x => EF.Functions.ILike(x.Name, pattern) ||
                x.Description != null && EF.Functions.ILike(x.Description, pattern));
        }
        return ServiceResult<List<RebootCoordinationGroup>>.Ok(await query.OrderBy(x => x.Name).ThenBy(x => x.Id).ToListAsync());
    }

    public async Task<ServiceResult<List<RebootCoordinationDeviceDto>>> DevicesAsync(int groupId)
    {
        if (!await access.AllowedAsync(Constants.Permissions.RebootCoordinationView))
            return ServiceResult<List<RebootCoordinationDeviceDto>>.Fail("SharedResource.Forbidden");
        await using var db = await factory.CreateContextAsync();
        var members = db.Set<RebootCoordinationMember>();
        return ServiceResult<List<RebootCoordinationDeviceDto>>.Ok(await db.Devices.AsNoTracking()
            .Where(d => (d.ArchivedAtUtc == null && d.ProvisionStatus == DeviceProvisionStatus.Provisioned &&
                d.AgentPlatform == AgentPlatform.Windows && d.Os != null && d.Os.Caption != null &&
                d.Os.Caption.ToLower().Contains("server")) || members.Any(m => m.GroupId == groupId && m.DeviceId == d.Id))
            .OrderBy(d => d.Name).ThenBy(d => d.Id)
            .Select(d => new RebootCoordinationDeviceDto(d.Id, d.Name,
                d.ArchivedAtUtc == null && d.ProvisionStatus == DeviceProvisionStatus.Provisioned &&
                d.AgentPlatform == AgentPlatform.Windows && d.Os != null && d.Os.Caption != null && d.Os.Caption.ToLower().Contains("server"),
                members.Where(m => m.DeviceId == d.Id).Select(m => (int?)m.GroupId).FirstOrDefault())).ToListAsync());
    }

    public async Task<ServiceResult<RebootCoordinationGroup>> SaveAsync(RebootCoordinationGroup input)
    {
        if (!await access.AllowedAsync(Constants.Permissions.RebootCoordinationEdit))
            return ServiceResult<RebootCoordinationGroup>.Fail("SharedResource.Forbidden");
        var ids = input.Members.Select(x => x.DeviceId).Distinct().ToArray();
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 200 || input.Description?.Length > 2000 ||
            ids.Length < 2 || input.MinimumAvailablePeers < 1 ||
            (!input.RequireAllOtherMembers && input.MinimumAvailablePeers >= ids.Length) ||
            input.CheckinFreshnessMinutes is < 1 or > 60 || input.StabilizationMinutes is < 1 or > 60 ||
            input.RecoveryTimeoutMinutes is < 5 or > 1440 || input.RecoveryTimeoutMinutes <= input.StabilizationMinutes)
            return ServiceResult<RebootCoordinationGroup>.Fail("RebootCoordination.Validation");
        await using var db = await factory.CreateContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await RebootCoordinationRuntime.LockAsync(db);
        var entity = input.Id == 0 ? new RebootCoordinationGroup() :
            await db.Set<RebootCoordinationGroup>().Include(x => x.Members).SingleOrDefaultAsync(x => x.Id == input.Id);
        if (entity is null) return ServiceResult<RebootCoordinationGroup>.Fail("Common.NotFound", input.Id);
        if (entity.ReservationId != null) return ServiceResult<RebootCoordinationGroup>.Fail("RebootCoordination.Active");
        if (input.Id != 0 && entity.Revision != input.Revision)
            return ServiceResult<RebootCoordinationGroup>.Fail("RebootCoordination.Conflict");
        var eligible = await db.Devices.CountAsync(d => ids.Contains(d.Id) && d.ArchivedAtUtc == null &&
            d.ProvisionStatus == DeviceProvisionStatus.Provisioned && d.AgentPlatform == AgentPlatform.Windows &&
            d.Os != null && d.Os.Caption != null && d.Os.Caption.ToLower().Contains("server"));
        if (eligible != ids.Length) return ServiceResult<RebootCoordinationGroup>.Fail("RebootCoordination.InvalidMembers");
        if (await db.Set<RebootCoordinationMember>().AnyAsync(m => ids.Contains(m.DeviceId) && m.GroupId != input.Id))
            return ServiceResult<RebootCoordinationGroup>.Fail("RebootCoordination.MemberInUse");
        var name = input.Name.Trim();
        if (await db.Set<RebootCoordinationGroup>().AnyAsync(g => g.Id != input.Id && g.Name == name))
            return ServiceResult<RebootCoordinationGroup>.Fail("Common.AlreadyExists", name);
        entity.Name = name;
        entity.Description = input.Description?.Trim();
        entity.RequireAllOtherMembers = input.RequireAllOtherMembers;
        entity.MinimumAvailablePeers = input.RequireAllOtherMembers ? 1 : input.MinimumAvailablePeers;
        entity.CheckinFreshnessMinutes = input.CheckinFreshnessMinutes;
        entity.StabilizationMinutes = input.StabilizationMinutes;
        entity.RecoveryTimeoutMinutes = input.RecoveryTimeoutMinutes;
        entity.Revision = Guid.NewGuid();
        entity.Members.RemoveAll(m => !ids.Contains(m.DeviceId));
        foreach (var id in ids.Where(id => entity.Members.All(m => m.DeviceId != id)))
            entity.Members.Add(new RebootCoordinationMember { DeviceId = id });
        if (input.Id == 0) db.Add(entity);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult<RebootCoordinationGroup>.Ok(entity);
    }

    public async Task<ServiceResult> DeleteManyAsync(IEnumerable<int> ids)
    {
        if (!await access.AllowedAsync(Constants.Permissions.RebootCoordinationEdit))
            return ServiceResult.Fail("SharedResource.Forbidden");
        var selected = ids.Distinct().ToArray();
        await using var db = await factory.CreateContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await RebootCoordinationRuntime.LockAsync(db);
        var entities = await db.Set<RebootCoordinationGroup>().Where(x => selected.Contains(x.Id)).ToListAsync();
        if (entities.Count != selected.Length) return ServiceResult.Fail("RebootCoordination.Conflict");
        if (entities.Any(x => x.ReservationId != null)) return ServiceResult.Fail("RebootCoordination.Active");
        db.RemoveRange(entities);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Ok();
    }
    public async Task<ServiceResult> ResetAsync(int id, Guid revision)
    {
        if (!await access.AllowedAsync(Constants.Permissions.RebootCoordinationEdit))
            return ServiceResult.Fail("SharedResource.Forbidden");
        await using var db = await factory.CreateContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await RebootCoordinationRuntime.LockAsync(db);
        var group = await db.Set<RebootCoordinationGroup>().SingleOrDefaultAsync(x => x.Id == id);
        if (group is null || group.Revision != revision) return ServiceResult.Fail("RebootCoordination.Conflict");
        var now = DateTime.UtcNow;
        var owner = await db.Set<RebootCoordinationAgentState>().SingleOrDefaultAsync(x => x.DeviceId == group.RebootingDeviceId);
        if (!RebootCoordinationRuntime.TimedOut(group, now) || owner is null || owner.SeenAtUtc < now.AddSeconds(-90))
            return ServiceResult.Fail("RebootCoordination.ResetUnavailable");
        var user = await access.CurrentUserAsync();
        db.AuditLogs.Add(new AuditLog { AppUserId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!),
            UserName = user.Identity?.Name ?? "", ObjectType = nameof(RebootCoordinationGroup),
            ObjectId = group.Id, ObjectName = group.Name, AuditType = AuditType.Update,
            ObjectJson = System.Text.Json.JsonSerializer.Serialize(new { Operation = "ReviewRebootRecovery",
                group.ReservationId, group.RebootingDeviceId, group.ReservedBootId, CurrentBootId = owner.BootId }) });
        RebootCoordinationRuntime.Clear(group);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Ok();
    }

}
