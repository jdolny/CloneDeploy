using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed class NetworkEdit
{
    public int Id { get; init; }
    public Guid Revision { get; init; }
    public string Name { get; set; } = "";
    public int? SnmpTemplateId { get; set; }
    public int? SnmpCredentialId { get; set; }
    public int SnmpPort { get; set; } = 161;
    public NetworkDeviceType DeviceType { get; set; }
    public string Address { get; set; } = "";
    public string? Description { get; set; }
    public bool Enabled { get; set; }
    public int? ProbeId { get; set; }
    public int? TcpPort { get; set; }
    public List<MonitoringOption> Checks { get; set; } = [];
    public List<MonitoringOption> Profiles { get; set; } = [];
}

public sealed record NetworkStatus(string Name, bool? Healthy, string? Detail, double? Milliseconds, DateTime? CheckedUtc,
    SnmpSystemInfo? SystemInfo = null, DateTime? SnmpCollectedUtc = null, SnmpHardware? Hardware = null)
{
    public int Interval { get; init; }
    public List<string?> Sources { get; init; } = [];
}
public sealed record NetworkRow(NetworkEdit Target, string? Probe, string Status, List<NetworkStatus> Checks);
public sealed record InterfaceInventory(DateTime? CollectedUtc, SnmpInterfaces? Snapshot, bool Stale);
public sealed record NetworkHistory(DateTime Start, DateTime End, List<MonitorSeries> Charts);

public sealed partial class MonitoringAdministration
{
    public Task<ServiceResult<bool>> ProbeAsync(int deviceId) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync() || !await access.AllowedAsync(Constants.Permissions.DeviceView))
            return ServiceResult<bool>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        return ServiceResult<bool>.Ok(await db.Set<NetworkProbe>().AnyAsync(p => p.DeviceId == deviceId));
    }, logger);

    public Task<ServiceResult> SetProbeAsync(int deviceId, bool enabled) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync() || !await access.AllowedAsync(Constants.Permissions.DeviceView)) return ServiceResult.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var name = await DeviceGroupMembershipQuery.AllDevices(db).Where(d => d.Id == deviceId).Select(d => d.Name).SingleOrDefaultAsync();
        if (name == null) return ServiceResult.Fail("Monitoring.InvalidTargets");
        var probe = await db.Set<NetworkProbe>().FindAsync(deviceId);
        if ((probe != null) == enabled) return ServiceResult.Ok();
        if (enabled)
        {
            probe = new NetworkProbe { DeviceId = deviceId, Revision = Guid.NewGuid() };
            db.Add(probe);
        }
        else
        {
            if (await db.Set<NetworkTarget>().AnyAsync(t => t.ProbeId == deviceId)) return ServiceResult.Fail("Monitoring.ProbeInUse");
            db.Remove(probe!);
        }
        return await CommitAsync(db, probe!, name, enabled ? AuditType.Create : AuditType.Delete, new { deviceId, enabled });
    }, logger, mapError: MapError);

    public Task<ServiceResult<List<MonitoringOption>>> ProbesAsync() => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult<List<MonitoringOption>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var devices = DeviceGroupMembershipQuery.AllDevices(db);
        return ServiceResult<List<MonitoringOption>>.Ok(await devices.Where(d => db.Set<NetworkProbe>().Any(p => p.DeviceId == d.Id))
            .OrderBy(d => d.Name).Select(d => new MonitoringOption(d.Id, d.Name)).ToListAsync());
    }, logger);

    public async Task<bool> CanBindSnmpAsync() => await CanEditAsync() && await access.AllowedAsync(Constants.Permissions.AdminOnly);

    public Task<ServiceResult<List<MonitoringOption>>> SnmpCredentialsAsync() => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanBindSnmpAsync()) return ServiceResult<List<MonitoringOption>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        return ServiceResult<List<MonitoringOption>>.Ok(await db.ManagedCredentials.IgnoreQueryFilters()
            .Where(c => c.Kind == CredentialKind.SnmpV2c || c.Kind == CredentialKind.SnmpV3)
            .OrderBy(c => c.Name).Select(c => new MonitoringOption(c.Id, c.Name)).ToListAsync());
    }, logger);

    public Task<ServiceResult<List<SnmpTemplate>>> TemplatesAsync() => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanBindSnmpAsync()) return ServiceResult<List<SnmpTemplate>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        return ServiceResult<List<SnmpTemplate>>.Ok(await db.Set<SnmpTemplate>().AsNoTracking().OrderBy(t => t.Name).ToListAsync());
    }, logger);

    public Task<ServiceResult> CreateTemplateAsync(string name, SnmpHardwarePlan plan) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanBindSnmpAsync()) return ServiceResult.Fail(Forbidden);
        if (!ValidText(name, null) || !plan.Valid()) return ServiceResult.Fail("Monitoring.InvalidTemplate");
        await using var db = await factory.CreateContextAsync();
        var item = new SnmpTemplate { Name = name.Trim(), PlanJson = System.Text.Json.JsonSerializer.Serialize(plan) };
        db.Add(item);
        return await CommitAsync(db, item, item.Name, AuditType.Create, plan);
    }, logger, mapError: MapError);

    public Task<ServiceResult> DeleteTemplateAsync(int id) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanBindSnmpAsync() || id <= 0) return ServiceResult.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var item = await db.Set<SnmpTemplate>().FindAsync(id);
        if (item == null) return ServiceResult.Fail(Conflict);
        if (await db.Set<NetworkTarget>().AnyAsync(t => t.SnmpTemplateId == id)) return ServiceResult.Fail("Monitoring.TemplateInUse");
        db.Remove(item);
        return await CommitAsync(db, item, item.Name, AuditType.Delete, new { id });
    }, logger, mapError: MapError);

    public Task<ServiceResult> SaveTargetAsync(NetworkEdit input) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        if (!System.Enum.IsDefined(input.DeviceType) || !ValidText(input.Name, input.Description) || !NetworkSettings.ValidHost(input.Address?.Trim()))
            return ServiceResult.Fail("Monitoring.InvalidAddress");
        await using var db = await factory.CreateContextAsync();
        var target = input.Id == 0 ? new NetworkTarget() : await db.Set<NetworkTarget>().Include(t => t.Profiles)
            .SingleOrDefaultAsync(t => t.Id == input.Id);
        if (target == null || target.Revision != input.Revision) return ServiceResult.Fail(Conflict);
        var bindingChanged = target.SnmpCredentialId != input.SnmpCredentialId || target.SnmpPort != input.SnmpPort;
        if ((bindingChanged || target.SnmpTemplateId != input.SnmpTemplateId || target.SnmpCredentialId != null &&
            (target.Address != input.Address!.Trim() || target.ProbeId != input.ProbeId)) && !await CanBindSnmpAsync())
            return ServiceResult.Fail(Forbidden);
        if (input.SnmpTemplateId is int template && (input.SnmpCredentialId == null ||
            !await db.Set<SnmpTemplate>().AnyAsync(t => t.Id == template))) return ServiceResult.Fail("Monitoring.InvalidTemplate");
        if (input.SnmpPort is < 1 or > 65535 || input.SnmpCredentialId is int credential &&
            !await db.ManagedCredentials.IgnoreQueryFilters().AnyAsync(c => c.Id == credential &&
                (c.Kind == CredentialKind.SnmpV2c || c.Kind == CredentialKind.SnmpV3)))
            return ServiceResult.Fail("Monitoring.InvalidSnmpTarget");
        if (input.ProbeId is int probe && !await DeviceGroupMembershipQuery.AllDevices(db)
                .AnyAsync(d => d.Id == probe && db.Set<NetworkProbe>().Any(p => p.DeviceId == d.Id)))
            return ServiceResult.Fail("Monitoring.TargetProbeUnavailable");
        var profiles = input.Profiles.Select(p => p.Id).Distinct().ToArray();
        if (input.TcpPort is < 1 or > 65535) return ServiceResult.Fail("Monitoring.InvalidNetwork");
        await using var tx = input.TcpPort != null ? await db.Database.BeginTransactionAsync() : null;
        var checkIds = input.Checks.Select(c => c.Id).ToHashSet();
        if (input.TcpPort is int port)
        {
            var key = $"TCP {port}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(682947235, {port})");
            var tcp = await db.Set<MonitorDefinition>().SingleOrDefaultAsync(m => m.BuiltInKey == key);
            if (tcp == null)
            {
                var name = key;
                for (int i = 1; await db.Set<MonitorDefinition>().AnyAsync(m => m.Name == name); i++)
                    name = $"{key} (Built-in {i})";
                tcp = new MonitorDefinition { Name = name, BuiltInKey = key, Type = MonitorType.TcpPort,
                    SampleSeconds = 60, Revision = Guid.NewGuid(),
                    SettingsJson = MonitorCatalog.Encode(new NetworkSettings { Port = port, TrackLatency = true }) };
                db.Add(tcp);
                await db.SaveChangesAsync();
            }
            checkIds.Add(tcp.Id);
        }
        var checks = checkIds.ToArray();
        var direct = await DirectAsync(db, checks, true);
        if (direct == null) return ServiceResult.Fail("Monitoring.InvalidTargets");
        if (input.Enabled && profiles.Length + checks.Length == 0)
            return ServiceResult.Fail("Monitoring.TargetProfileRequired");
        var changed = bindingChanged || input.Id == 0 || target.Address != input.Address!.Trim() || target.Enabled != input.Enabled ||
            target.ProbeId != input.ProbeId;
        // The worker reconciles individual check additions and removals. Keep unaffected checks' state and incidents.
        if (changed) target.CheckRevision = Guid.NewGuid();
        target.Profiles = await db.Set<MonitoringProfile>().Where(p => p.Network && p.DirectCheckId == null && profiles.Contains(p.Id)).ToListAsync();
        if (target.Profiles.Count != profiles.Length)
            return ServiceResult.Fail("Monitoring.TargetProfileUnavailable");
        target.Profiles.AddRange(direct);
        if (input.Enabled && input.SnmpCredentialId == null && (direct.Any(p => p.Monitors.Any(m => m.Type is MonitorType.SnmpSystem or MonitorType.SnmpValue)) ||
            await db.Set<MonitoringProfile>()
                .AnyAsync(p => profiles.Contains(p.Id) && p.Monitors.Any(m => m.Type == MonitorType.SnmpSystem || m.Type == MonitorType.SnmpValue))))
            return ServiceResult.Fail("Monitoring.InvalidSnmpTarget");
        target.SnmpTemplateId = input.SnmpTemplateId;
        target.SnmpCredentialId = input.SnmpCredentialId;
        target.SnmpPort = input.SnmpPort;
        target.DeviceType = input.DeviceType;
        target.Name = input.Name.Trim();
        target.Address = input.Address!.Trim();
        target.Description = input.Description;
        target.Enabled = input.Enabled;
        target.ProbeId = input.ProbeId;
        target.Revision = Guid.NewGuid();
        if (input.Id == 0) db.Add(target);
        var saved = await CommitAsync(db, target, target.Name, input.Id == 0 ? AuditType.Create : AuditType.Update,
            new { target.DeviceType, target.Address, target.Enabled, target.ProbeId, target.SnmpCredentialId, target.SnmpPort, target.SnmpTemplateId, checks, profiles });
        if (tx != null && saved.Success) await tx.CommitAsync();
        return saved;
    }, logger, mapError: MapError);

    public Task<ServiceResult> DeleteTargetAsync(int id, Guid revision) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var item = await db.Set<NetworkTarget>().FindAsync(id);
        if (item == null || item.Revision != revision) return ServiceResult.Fail(Conflict);
        if (await db.Set<NetworkDependency>().AnyAsync(l => l.ParentId == id))
            return ServiceResult.Fail("Monitoring.ParentInUse");
        db.Remove(item);
        return await CommitAsync(db, item, item.Name, AuditType.Delete, new { id, revision });
    }, logger, mapError: MapError);

    public Task<ServiceResult<List<NetworkRow>>> NetworkAsync(int? targetId = null) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<List<NetworkRow>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var now = DateTime.UtcNow;
        var unavailable = await NetworkAssignments.Unavailable(db, now).ToHashSetAsync();
        var blocked = (await NetworkDependencies.ReadAsync(db, now, default)).Blocked;
        var targets = await db.Set<NetworkTarget>().Where(t => targetId == null || t.Id == targetId).AsNoTracking().AsSplitQuery().Include(t => t.Profiles).ThenInclude(p => p.Monitors)
            .Include(t => t.Probe!).ThenInclude(p => p.Device).OrderBy(t => t.Name).ToListAsync();
        var states = await db.Set<NetworkCheckState>().Where(s => targetId == null || s.TargetId == targetId).AsNoTracking().ToDictionaryAsync(s => (s.TargetId, s.MonitorId));
        var result = new List<NetworkRow>();
        foreach (var t in targets)
        {
            var rows = new List<NetworkStatus>();
            var checks = t.Profiles.Where(p => t.Enabled && p.Network && p.Enabled)
                .SelectMany(p => p.Monitors).Where(m => NetworkAssignments.Types.Contains(m.Type)).DistinctBy(m => m.Id);
            foreach (var m in checks.OrderBy(m => m.Name))
            {
                var s = states.GetValueOrDefault((t.Id, m.Id));
                if (blocked.Contains(-t.Id) || unavailable.Contains(-t.Id) || s == null || s.TargetRevision != t.CheckRevision || s.MonitorRevision != m.Revision ||
                    s.CheckedUtc == null || s.CheckedUtc < now.AddSeconds(-2 * m.SampleSeconds - 30))
                    rows.Add(new(m.Name, null, null, null, s?.CheckedUtc));
                else rows.Add(new(m.Name, s.Healthy, s.Detail, s.Milliseconds, s.CheckedUtc));
                rows[^1] = rows[^1] with { Interval = m.SampleSeconds, Sources = t.Profiles.Where(p => p.Enabled && p.Monitors.Any(x => x.Id == m.Id)).Select(p => p.DirectCheckId != null ? null : p.Name).ToList() };
                if (s?.SnmpSystemJson != null && s.TargetRevision == t.CheckRevision && s.MonitorRevision == m.Revision)
                    rows[^1] = rows[^1] with { SystemInfo = System.Text.Json.JsonSerializer.Deserialize<SnmpSystemInfo>(s.SnmpSystemJson),
                        Hardware = s.HardwareJson == null ? null : System.Text.Json.JsonSerializer.Deserialize<SnmpHardware>(s.HardwareJson),
                        SnmpCollectedUtc = s.SnmpCollectedUtc };
            }
            var status = TargetHealth(t.Enabled, blocked.Contains(-t.Id), rows.Select(r => r.Healthy));
            result.Add(new(new NetworkEdit
            {
                SnmpTemplateId = t.SnmpTemplateId, SnmpCredentialId = t.SnmpCredentialId, SnmpPort = t.SnmpPort,
                Id = t.Id, Name = t.Name, DeviceType = t.DeviceType, Revision = t.Revision, Description = t.Description, Address = t.Address,
                Enabled = t.Enabled, ProbeId = t.ProbeId,
                Checks = t.Profiles.Where(p => p.DirectCheckId != null).SelectMany(p => p.Monitors).Select(m => new MonitoringOption(m.Id, m.Name) { Snmp = m.Type is MonitorType.SnmpSystem or MonitorType.SnmpValue, TcpPort = m.Type == MonitorType.TcpPort && m.BuiltInKey != null ? ((NetworkSettings)m.ReadSettings()).Port : null }).ToList(),
                Profiles = t.Profiles.Where(p => p.DirectCheckId == null).OrderBy(p => p.Name).Select(p => new MonitoringOption(p.Id, p.Name) { Snmp = p.Monitors.Any(m => m.Type is MonitorType.SnmpSystem or MonitorType.SnmpValue) }).ToList()
            }, t.Probe?.Device.Name, status, rows));
        }
        return ServiceResult<List<NetworkRow>>.Ok(result);
    }, logger);

    public Task<ServiceResult<(List<MonitorIncident>, List<MonitorIncident>)>> TargetAlertsAsync(int id) =>
        ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync() || id <= 0)
            return ServiceResult<(List<MonitorIncident>, List<MonitorIncident>)>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var incidents = db.Set<MonitorIncident>().AsNoTracking().Where(a => a.DeviceId == -id).OrderByDescending(a => a.ChangedUtc);
        var active = await incidents.Where(a => a.ClosedUtc == null).ToListAsync();
        var recent = await incidents.Where(a => a.ClosedUtc != null).Take(20).ToListAsync();
        return ServiceResult<(List<MonitorIncident>, List<MonitorIncident>)>.Ok((active, recent));
    }, logger);

    public Task<ServiceResult<InterfaceInventory>> InterfacesAsync(int id) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<InterfaceInventory>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var result = await (from snapshot in db.Set<NetworkInterfaceSnapshot>()
            join target in db.Set<NetworkTarget>() on snapshot.TargetId equals target.Id
            join monitor in db.Set<MonitorDefinition>() on snapshot.MonitorId equals monitor.Id
            join state in db.Set<NetworkCheckState>() on new { snapshot.TargetId, snapshot.MonitorId }
                equals new { state.TargetId, state.MonitorId }
            where target.Id == id && target.CheckRevision == snapshot.TargetRevision &&
                monitor.Revision == snapshot.MonitorRevision && monitor.Type == MonitorType.SnmpSystem &&
                NetworkAssignments.Targets(db).Any(a => a.DeviceId == -id && a.MonitorId == monitor.Id)
            orderby snapshot.CollectedUtc descending
            select new { snapshot.CollectedUtc, snapshot.Payload, state.CheckedUtc, state.Healthy, monitor.SampleSeconds })
            .FirstOrDefaultAsync();
        var stale = result != null && (result.Healthy != true || result.CheckedUtc != result.CollectedUtc ||
            result.CollectedUtc < DateTime.UtcNow.AddSeconds(-2 * result.SampleSeconds - 30));
        return ServiceResult<InterfaceInventory>.Ok(new(result?.CollectedUtc, SnmpInterfaces.Unpack(result?.Payload), stale));
    }, logger);

    public Task<ServiceResult<NetworkHistory>> NetworkHistoryAsync(int id, int hours) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<NetworkHistory>.Fail(Forbidden);
        if (hours is not (1 or 6 or 24 or 168 or 720)) return ServiceResult<NetworkHistory>.Fail("Monitoring.Invalid");
        await using var db = await factory.CreateContextAsync();
        var end = DateTime.UtcNow;
        var start = end.AddHours(-hours);
        var seconds = Math.Max(10, hours * 10);
        var data = from s in db.Set<NetworkSample>()
                   join n in db.Set<NetworkTarget>() on s.TargetId equals n.Id
                   join m in db.Set<MonitorDefinition>() on s.MonitorId equals m.Id
                   where s.TargetId == id && s.TargetRevision == n.CheckRevision && s.MonitorRevision == m.Revision &&
                       s.AtUtc >= start && s.AtUtc <= end
                   select new { s.AtUtc, Sample = s.Reading ?? s.Milliseconds, m.Id, m.Name, m.Type, m.SampleSeconds };
        var buckets = await data.GroupBy(x => new { x.Id, x.Name, x.Type, x.SampleSeconds,
            Bucket = Math.Floor((x.AtUtc - start).TotalSeconds / seconds) }).Select(g => new
            {
                g.Key.Id, g.Key.Name, g.Key.Type, g.Key.SampleSeconds, At = g.Max(x => x.AtUtc),
                Average = g.Average(x => x.Sample), Min = g.Min(x => x.Sample),
                Max = g.Max(x => x.Sample), Count = g.Count()
            }).ToListAsync();
        var ids = buckets.Where(x => x.Type == MonitorType.SnmpValue).Select(x => x.Id).Distinct().ToArray();
        var units = ids.Length == 0 ? new Dictionary<int, string>() : (await db.Set<MonitorDefinition>().AsNoTracking()
            .Where(m => ids.Contains(m.Id) && m.Type == MonitorType.SnmpValue).ToListAsync())
            .ToDictionary(m => m.Id, m => ((NetworkSettings)m.ReadSettings()).Metric!.Unit);
        var series = buckets.GroupBy(x => new { x.Id, x.Name, x.Type, x.SampleSeconds }).Select(g =>
            new MonitorSeries(g.Key.Id, g.Key.Name, g.Key.Type, Math.Max(seconds, g.Key.SampleSeconds),
                g.OrderBy(x => x.At).Select(x => new MetricPoint(x.At, x.Average, x.Min, x.Max, x.Count)).ToList(), units.GetValueOrDefault(g.Key.Id))).ToList();
        return ServiceResult<NetworkHistory>.Ok(new(start, end, series));
    }, logger);
}
