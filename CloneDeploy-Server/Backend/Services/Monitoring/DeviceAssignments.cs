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
    public bool Remove { get; set; }
}

public sealed partial class MonitoringAdministration
{
    public Task<ServiceResult<List<MonitoringOption>>> QuickChecksAsync(bool network) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<List<MonitoringOption>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        return ServiceResult<List<MonitoringOption>>.Ok(await db.Set<MonitorDefinition>()
            .Where(m => m.BuiltInKey != null && m.Type != MonitorType.TcpPort && NetworkAssignments.Types.Contains(m.Type) == network)
            .OrderBy(m => m.Type).ThenBy(m => m.Name)
            .Select(m => new MonitoringOption(m.Id, m.Name) { Snmp = m.Type == MonitorType.SnmpSystem }).ToListAsync());
    }, logger);

    internal static async Task SeedChecksAsync(CloneDeployDbContext db, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(682947235, 0)", ct);
        var existing = await db.Set<MonitorDefinition>().Select(m => new { m.Name, m.BuiltInKey }).ToListAsync(ct);
        var names = existing.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        void Add(string name, MonitorType type, MonitorSettings? settings = null)
        {
            if (existing.Any(m => m.BuiltInKey == name)) return;
            var label = name;
            for (int i = 1; !names.Add(label); i++) label = $"{name} (Built-in {i})";
            var spec = MonitorCatalog.Get(type);
            settings ??= spec.Create();
            if (settings is NetworkSettings net) net.TrackLatency = type != MonitorType.SnmpSystem;
            if (settings.Validate() != null) throw new InvalidOperationException(name);
            db.Add(new MonitorDefinition { Name = label, BuiltInKey = name, Revision = Guid.NewGuid(), Type = type,
                SettingsJson = MonitorCatalog.Encode(settings), SampleSeconds = type == MonitorType.SnmpSystem ? 300 : 60,
                Reporting = spec.SupportsHistory ? MonitorReporting.AlertsAndHistory : MonitorReporting.AlertsOnly });
        }
        Add("Ping", MonitorType.Ping);
        Add("HTTP", MonitorType.Http, new NetworkSettings { Port = 80, UseTls = false });
        Add("HTTPS", MonitorType.Http);
        Add("DNS", MonitorType.Dns);
        Add("TCP 443", MonitorType.TcpPort);
        Add("SNMP system", MonitorType.SnmpSystem);
        Add("CPU usage", MonitorType.CpuUsage);
        Add("Memory usage", MonitorType.MemoryUsage);
        Add("Disk usage", MonitorType.DiskUsage);
        Add("Device offline", MonitorType.DeviceOffline);
        Add("Firewall disabled", MonitorType.FirewallDisabled);
        Add("Firewall changed", MonitorType.FirewallChanged);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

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

    public Task<ServiceResult> AssignDevicesAsync(DeviceAssignments edit) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        var devices = edit.Devices.Select(x => x.Id).Distinct().ToArray();
        var groups = edit.Groups.Select(x => x.Id).Distinct().ToArray();
        var checks = edit.Checks.Select(x => x.Id).Distinct().ToArray();
        var profiles = edit.Profiles.Select(x => x.Id).Distinct().ToArray();
        if (devices.Length + groups.Length == 0 || profiles.Length + checks.Length == 0)
            return ServiceResult.Fail("Monitoring.MissingTargets");
        await using var db = await factory.CreateContextAsync();
        var selected = await DeviceGroupMembershipQuery.AllDevices(db).Where(d => devices.Contains(d.Id)).ToListAsync();
        var selectedGroups = await db.DeviceGroups.Where(g => groups.Contains(g.Id)).ToListAsync();
        var rows = await db.Set<MonitoringProfile>().Where(p => p.DirectCheckId == null && !p.Network && profiles.Contains(p.Id))
            .Include(p => p.Monitors).ToListAsync();
        var direct = await DirectAsync(db, checks, false, edit.Remove);
        if (selected.Count != devices.Length || selectedGroups.Count != groups.Length || rows.Count != profiles.Length || direct == null)
            return ServiceResult.Fail("Monitoring.InvalidTargets");
        rows.AddRange(direct);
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
                if (edit.Remove) row.Devices.Remove(device);
                else if (!row.Devices.Contains(device))
                {
                    var platform = PolicyPlatformRules.Parse(device.AgentPlatform);
                    if ((row.Platforms & platform) == 0 || !row.Monitors.Any(m => Compatible(m.Type, platform) &&
                        (m.Type != MonitorType.Script || (m.Platforms() & platform) != 0)))
                        return ServiceResult.Fail("Monitoring.PlatformMismatch");
                    row.Devices.Add(device);
                }
            }
            foreach (var group in selectedGroups)
            {
                if (edit.Remove) row.Groups.Remove(group);
                else if (!row.Groups.Contains(group)) row.Groups.Add(group);
            }
            row.Revision = Guid.NewGuid();
        }
        return await CommitAsync(db, rows[0], "Device assignments", AuditType.Update,
            new { devices, groups, checks, profiles, edit.Remove });
    }, logger, mapError: MapError);
}
