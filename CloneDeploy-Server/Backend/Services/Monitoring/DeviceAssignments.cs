using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed class DeviceAssignments
{
    public List<MonitoringOption> Devices { get; } = [];
    public List<MonitoringOption> Groups { get; } = [];
    public List<MonitoringOption> Checks { get; } = [];
    public List<MonitoringOption> Profiles { get; } = [];
    public List<MonitoringOption> Inherited { get; } = [];
    internal int[] OriginalAssignments { get; init; } = [];
    public bool? ProbeEnabled { get; set; }
    public bool Remove { get; set; }
}

public sealed partial class MonitoringAdministration
{
    private static string DirectName(MonitorDefinition check)
    {
        var name = $"Direct · {check.Id} · {check.Name}";
        return name.Length <= 200 ? name : name[..200];
    }

    // One shared, single-check assignment per definition keeps scheduling, maintenance and
    // notification matching on the same path as ordinary profiles. Never edit these as profiles.
    private static async Task<List<MonitoringProfile>?> DirectAsync(CloneDeployDbContext db, int[] ids, bool network, bool remove = false)
    {
        if (ids.Length == 0) return [];
        var checks = await db.Set<MonitorDefinition>().Where(m => ids.Contains(m.Id)).ToListAsync();
        if (checks.Count != ids.Length || checks.Any(m => NetworkAssignments.Types.Contains(m.Type) != network)) return null;
        var rows = await db.Set<MonitoringProfile>().Where(p => p.DirectCheckId != null && ids.Contains(p.DirectCheckId.Value))
            .Include(p => p.Monitors).ToListAsync();
        if (!remove)
            foreach (var check in checks.Where(m => rows.All(p => p.DirectCheckId != m.Id)))
            {
                var row = new MonitoringProfile { DirectCheckId = check.Id, Network = network, Name = DirectName(check),
                    Revision = Guid.NewGuid(), Enabled = true, Monitors = [check] };
                db.Add(row);
                rows.Add(row);
            }
        return rows;
    }

    public sealed record GroupAssignment(string Name, bool Enabled, bool Direct, string[] Checks);

    public Task<ServiceResult<List<GroupAssignment>>> GroupAssignmentsAsync(int groupId) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync() || !await access.AllowedAsync(Constants.Permissions.DeviceGroupView))
            return ServiceResult<List<GroupAssignment>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var assignments = await db.Set<MonitoringProfile>().Where(p => !p.Network && p.Groups.Any(g => g.Id == groupId))
            .OrderBy(p => p.DirectCheckId != null).ThenBy(p => p.Name)
            .Select(p => new GroupAssignment(p.Name, p.Enabled, p.DirectCheckId != null,
                p.Monitors.OrderBy(m => m.Name).Select(m => m.Name).ToArray())).ToListAsync();
        return ServiceResult<List<GroupAssignment>>.Ok(assignments);
    }, logger);

    public Task<ServiceResult<DeviceAssignments>> AssignmentsAsync(int? deviceId, int? groupId) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult<DeviceAssignments>.Fail(Forbidden);
        if (deviceId.HasValue == groupId.HasValue) return ServiceResult<DeviceAssignments>.Fail("Monitoring.InvalidTargets");
        await using var db = await factory.CreateContextAsync();
        var memberships = DeviceGroupMembershipQuery.ForDevice(db, deviceId ?? 0).Select(g => g.Id);
        var rows = await db.Set<MonitoringProfile>().AsNoTracking().Where(p => !p.Network &&
                (p.Devices.Any(d => d.Id == deviceId) || p.Groups.Any(g => g.Id == groupId || deviceId != null && memberships.Contains(g.Id))))
            .OrderBy(p => p.Name).Select(p => new
            {
                Profile = p, Groups = p.Groups.Where(g => memberships.Contains(g.Id)).Select(g => g.Name).ToList(),
                Direct = p.Devices.Any(d => d.Id == deviceId) || p.Groups.Any(g => g.Id == groupId),
                Checks = p.Monitors.OrderBy(m => m.Name).ToList()
            }).ToListAsync();
        var edit = new DeviceAssignments { OriginalAssignments = rows.Where(r => r.Direct).Select(r => r.Profile.Id).ToArray() };
        foreach (var row in rows)
        {
            var p = row.Profile;
            if (row.Direct && p.DirectCheckId != null)
                edit.Checks.AddRange(row.Checks.Select(m => new MonitoringOption(m.Id, m.Name) { Definition = m }));
            else if (row.Direct) edit.Profiles.Add(new(p.Id, p.Name));
            if (p.Enabled && deviceId != null && row.Groups.Count > 0)
            {
                var source = string.Join(", ", row.Groups);
                if (p.DirectCheckId == null) source += $" · {p.Name}";
                edit.Inherited.AddRange(row.Checks.Select(m => new MonitoringOption(m.Id, m.Name) { Definition = m, Source = source }));
            }
        }
        return ServiceResult<DeviceAssignments>.Ok(edit);
    }, logger);

    public Task<ServiceResult> AssignDevicesAsync(DeviceAssignments edit) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        var devices = edit.Devices.Select(x => x.Id).Distinct().ToArray();
        var groups = edit.Groups.Select(x => x.Id).Distinct().ToArray();
        if (edit.Remove && edit.Checks.Any(c => c.Draft != null)) return ServiceResult.Fail("Monitoring.InvalidTargets");
        await using var db = await factory.CreateContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        if (edit.ProbeEnabled is bool enabled)
        {
            if (devices.Length != 1 || groups.Length != 0 || edit.Remove) return ServiceResult.Fail("Monitoring.InvalidTargets");
            var probe = await SetProbeAsync(db, devices[0], enabled);
            if (!probe.Success) return probe;
        }
        var prior = await db.Set<MonitoringProfile>().Where(p => !p.Network &&
            (p.Devices.Any(d => devices.Contains(d.Id)) || p.Groups.Any(g => groups.Contains(g.Id))))
            .Include(p => p.Monitors).ToListAsync();
        var owners = prior.Where(p => p.DirectCheckId != null).Select(p => p.Id).ToArray();
        var checkIds = new HashSet<int>();
        var resolved = await ResolveChecksAsync(db, edit.Checks, checkIds, owners);
        if (!resolved.Success) return resolved;
        var checks = checkIds.ToArray();
        var profiles = edit.Profiles.Select(x => x.Id).Distinct().ToArray();
        if (devices.Length + groups.Length == 0 || profiles.Length + checks.Length + edit.OriginalAssignments.Length == 0)
            return ServiceResult.Fail("Monitoring.MissingTargets");
        var selected = await DeviceGroupMembershipQuery.AllDevices(db).Where(d => devices.Contains(d.Id)).ToListAsync();
        var selectedGroups = await db.DeviceGroups.Where(g => groups.Contains(g.Id)).ToListAsync();
        var rows = await db.Set<MonitoringProfile>().Where(p => p.DirectCheckId == null && !p.Network && profiles.Contains(p.Id))
            .Include(p => p.Monitors).ToListAsync();
        var direct = await DirectAsync(db, checks, false, edit.Remove);
        if (selected.Count != devices.Length || selectedGroups.Count != groups.Length || rows.Count != profiles.Length || direct == null)
            return ServiceResult.Fail("Monitoring.InvalidTargets");
        rows.AddRange(direct);
        var removed = prior.Where(p => edit.OriginalAssignments.Contains(p.Id) && !rows.Contains(p)).ToList();
        rows.AddRange(removed);
        if (rows.Count == 0) return ServiceResult.Fail("Monitoring.InvalidTargets");
        if (rows.Any(p => p.Monitors.Any(m => m.Type == MonitorType.Script)) && !await CanDeployAsync())
            return ServiceResult.Fail(Forbidden);
        var ids = rows.Select(p => p.Id).ToArray();
        await db.Set<MonitoringProfile>().Where(p => ids.Contains(p.Id)).AsSplitQuery()
            .Include(p => p.Devices.Where(d => devices.Contains(d.Id)))
            .Include(p => p.Groups.Where(g => groups.Contains(g.Id))).LoadAsync();
        foreach (var row in rows)
        {
            foreach (var device in selected)
            {
                if (edit.Remove || removed.Contains(row)) row.Devices.Remove(device);
                else if (!row.Devices.Contains(device) || edit.Checks.Any(c => c.Id == row.DirectCheckId && c.Draft != null))
                {
                    var platform = PolicyPlatformRules.Parse(device.AgentPlatform);
                    if ((row.Platforms & platform) == 0 || !row.Monitors.Any(m => Compatible(m.Type, platform) &&
                        (m.Type != MonitorType.Script || (m.Platforms() & platform) != 0)))
                        return ServiceResult.Fail("Monitoring.PlatformMismatch");
                    if (!row.Devices.Contains(device)) row.Devices.Add(device);
                }
            }
            foreach (var group in selectedGroups)
            {
                if (edit.Remove || removed.Contains(row)) row.Groups.Remove(group);
                else if (!row.Groups.Contains(group)) row.Groups.Add(group);
            }
            row.Revision = Guid.NewGuid();
        }
        var saved = await CommitAsync(db, rows[0], "Device assignments", AuditType.Update,
            new { devices, groups, checks, profiles, edit.Remove, removed = removed.Select(p => p.Id).ToArray() });
        if (saved.Success) await tx.CommitAsync();
        return saved;
    }, logger, mapError: MapError);
}
