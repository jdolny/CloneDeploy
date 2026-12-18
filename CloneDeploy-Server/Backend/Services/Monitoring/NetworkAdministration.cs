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
    public int? SnmpCredentialId { get; set; }
    public int SnmpPort { get; set; } = 161;
    public NetworkDeviceType DeviceType { get; set; }
    public string Address { get; set; } = "";
    public string? Description { get; set; }
    public bool Enabled { get; set; }
    public int? ProbeId { get; set; }
    public List<MonitoringOption> Profiles { get; set; } = [];
}

public sealed record NetworkStatus(string Name, bool? Healthy, string? Detail, double? Milliseconds, DateTime? CheckedUtc,
    SnmpSystemInfo? SystemInfo = null, DateTime? SnmpCollectedUtc = null);
public sealed record NetworkRow(NetworkEdit Target, string? Probe, string Status, List<NetworkStatus> Checks);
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
        if ((bindingChanged || target.SnmpCredentialId != null &&
            (target.Address != input.Address!.Trim() || target.ProbeId != input.ProbeId)) && !await CanBindSnmpAsync())
            return ServiceResult.Fail(Forbidden);
        if (input.SnmpPort is < 1 or > 65535 || input.SnmpCredentialId is int credential &&
            !await db.ManagedCredentials.IgnoreQueryFilters().AnyAsync(c => c.Id == credential &&
                (c.Kind == CredentialKind.SnmpV2c || c.Kind == CredentialKind.SnmpV3)))
            return ServiceResult.Fail("Monitoring.InvalidSnmpTarget");
        if (input.ProbeId is int probe && !await DeviceGroupMembershipQuery.AllDevices(db)
                .AnyAsync(d => d.Id == probe && db.Set<NetworkProbe>().Any(p => p.DeviceId == d.Id)))
            return ServiceResult.Fail("Monitoring.InvalidTargets");
        var profiles = input.Profiles.Select(p => p.Id).Distinct().ToArray();
        var changed = bindingChanged || input.Id == 0 || target.Address != input.Address!.Trim() || target.Enabled != input.Enabled ||
            target.ProbeId != input.ProbeId || !target.Profiles.Select(p => p.Id).ToHashSet().SetEquals(profiles);
        if (changed) target.CheckRevision = Guid.NewGuid();
        target.Profiles = await db.Set<MonitoringProfile>().Where(p => p.Network && profiles.Contains(p.Id)).ToListAsync();
        if (target.Profiles.Count != profiles.Length || input.Enabled && profiles.Length == 0)
            return ServiceResult.Fail("Monitoring.InvalidTargets");
        if (input.Enabled && input.SnmpCredentialId == null && await db.Set<MonitoringProfile>()
                .AnyAsync(p => profiles.Contains(p.Id) && p.Monitors.Any(m => m.Type == MonitorType.SnmpSystem)))
            return ServiceResult.Fail("Monitoring.InvalidSnmpTarget");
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
        return await CommitAsync(db, target, target.Name, input.Id == 0 ? AuditType.Create : AuditType.Update,
            new { target.DeviceType, target.Address, target.Enabled, target.ProbeId, target.SnmpCredentialId, target.SnmpPort, profiles });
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
        var targets = await db.Set<NetworkTarget>().Where(t => targetId == null || t.Id == targetId).AsNoTracking().AsSplitQuery().Include(t => t.Profiles)
            .Include(t => t.Probe!).ThenInclude(p => p.Device).OrderBy(t => t.Name).ToListAsync();
        var states = await db.Set<NetworkCheckState>().Where(s => targetId == null || s.TargetId == targetId).AsNoTracking().ToDictionaryAsync(s => (s.TargetId, s.MonitorId));
        var pairs = await (from t in NetworkAssignments.Targets(db)
                           join m in db.Set<MonitorDefinition>() on t.MonitorId equals m.Id
                           where targetId == null || -t.DeviceId == targetId
                           select new { t.DeviceId, m.Id, m.Name, m.SampleSeconds, m.Revision }).Distinct().ToListAsync();
        var checks = pairs.ToLookup(p => -p.DeviceId);
        var result = new List<NetworkRow>();
        foreach (var t in targets)
        {
            var rows = new List<NetworkStatus>();
            foreach (var m in checks[t.Id].OrderBy(m => m.Name))
            {
                var s = states.GetValueOrDefault((t.Id, m.Id));
                if (blocked.Contains(-t.Id) || unavailable.Contains(-t.Id) || s == null || s.TargetRevision != t.CheckRevision || s.MonitorRevision != m.Revision ||
                    s.CheckedUtc == null || s.CheckedUtc < now.AddSeconds(-2 * m.SampleSeconds - 30))
                    rows.Add(new(m.Name, null, null, null, s?.CheckedUtc));
                else rows.Add(new(m.Name, s.Healthy, s.Detail, s.Milliseconds, s.CheckedUtc));
                if (s?.SnmpSystemJson != null && s.TargetRevision == t.CheckRevision && s.MonitorRevision == m.Revision)
                    rows[^1] = rows[^1] with { SystemInfo = System.Text.Json.JsonSerializer.Deserialize<SnmpSystemInfo>(s.SnmpSystemJson),
                        SnmpCollectedUtc = s.SnmpCollectedUtc };
            }
            var status = !t.Enabled ? "Disabled" : blocked.Contains(-t.Id) ? "Unreachable" : rows.Any(r => r.Healthy == false) ? "Failed" :
                rows.Count == 0 || rows.Any(r => r.Healthy == null) ? "Unknown" : "Healthy";
            result.Add(new(new NetworkEdit
            {
                SnmpCredentialId = t.SnmpCredentialId, SnmpPort = t.SnmpPort,
                Id = t.Id, Name = t.Name, DeviceType = t.DeviceType, Revision = t.Revision, Description = t.Description, Address = t.Address,
                Enabled = t.Enabled, ProbeId = t.ProbeId,
                Profiles = t.Profiles.OrderBy(p => p.Name).Select(p => new MonitoringOption(p.Id, p.Name)).ToList()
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
                   select new { s.AtUtc, s.Milliseconds, m.Id, m.Name, m.Type, m.SampleSeconds };
        var buckets = await data.GroupBy(x => new { x.Id, x.Name, x.Type, x.SampleSeconds,
            Bucket = Math.Floor((x.AtUtc - start).TotalSeconds / seconds) }).Select(g => new
            {
                g.Key.Id, g.Key.Name, g.Key.Type, g.Key.SampleSeconds, At = g.Max(x => x.AtUtc),
                Average = g.Average(x => x.Milliseconds), Min = g.Min(x => x.Milliseconds),
                Max = g.Max(x => x.Milliseconds), Count = g.Count()
            }).ToListAsync();
        var series = buckets.GroupBy(x => new { x.Id, x.Name, x.Type, x.SampleSeconds }).Select(g =>
            new MonitorSeries(g.Key.Id, g.Key.Name, g.Key.Type, Math.Max(seconds, g.Key.SampleSeconds),
                g.OrderBy(x => x.At).Select(x => new MetricPoint(x.At, x.Average, x.Min, x.Max, x.Count)).ToList())).ToList();
        return ServiceResult<NetworkHistory>.Ok(new(start, end, series));
    }, logger);
}
