using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed class NetworkEdit
{
    public static bool SupportsServiceHistory(MonitorType type) => type is MonitorType.Ping or
        MonitorType.Internet or MonitorType.Http or MonitorType.Dns or MonitorType.Ntp;

    public bool ShowPerformance => !IsService || ServiceCheck is { } check && SupportsServiceHistory(check.Type)
        && check.ReadSettings() is NetworkSettings { TrackLatency: true };

    public int? AvailabilityCheckId { get; set; } = DeviceAvailability.Automatic;
    public bool OfflineAlerts { get; set; } = true;
    public bool IsService { get; set; }
    public MonitorDefinition? ServiceCheck { get; set; }
    public NetworkInheritance Inherit { get; set; }
    public int[] ExcludedChecks { get; set; } = [];
    public int Id { get; init; }
    public Guid Revision { get; init; }
    public string Name { get; set; } = "";
    public SnmpHardwarePlan? Plan { get; init; }
    public int? SnmpTemplateId { get; set; }
    public int? ServiceCredentialId { get; set; }
    public int? SnmpCredentialId { get; set; }
    public int SnmpIntervalSeconds { get; set; } = 300;
    public int SnmpPort { get; set; } = 161;
    public NetworkDeviceType DeviceType { get; set; }
    public string Address { get; set; } = "";
    public string DisplayAddress => ServiceCheck is { Type: MonitorType.Internet } check &&
        check.ReadSettings() is NetworkSettings { Internet: { } options }
        ? string.Join(", ", options.Destinations) : Address;
    public string? Description { get; set; }
    public bool Enabled { get; set; }
    public int? ProbeId { get; set; }
    public List<MonitoringOption> Checks { get; set; } = [];
    public List<MonitoringOption> Profiles { get; set; } = [];
}

public sealed record NetworkStatus(string Name, bool? Healthy, string? Detail, double? Milliseconds, DateTime? CheckedUtc,
    SnmpSystemInfo? SystemInfo = null, DateTime? SnmpCollectedUtc = null, SnmpHardware? Hardware = null)
{
    public bool AutomaticSnmp { get; init; }
    public bool AutomaticPing { get; init; }
    public int MonitorId { get; init; }
    public DateTime? NextCheckUtc { get; init; }
    public ServiceInfo? Info { get; init; }
    public string? FingerprintBaseline { get; init; }
    public double? PacketLoss { get; init; }
    public string[]? DnsAnswers { get; init; }
    public string[]? DnsBaseline { get; init; }
    public int? CertificateDaysRemaining { get; init; }
    public string? CertificateSubject { get; init; }
    public DateTime? CertificateExpiresUtc { get; init; }
    public InternetDestination[]? Destinations { get; init; }
    public int Interval { get; init; }
    public NetworkSettings? Settings { get; init; }
    public List<string?> Sources { get; init; } = [];
}
public sealed record NetworkRow(NetworkEdit Target, string? Probe, MonitoringHealth Health, List<NetworkStatus> Checks, string Availability = "Unknown")
{
    public string Status => MonitoringAdministration.HealthKey(Health);
}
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
        await using var db = await factory.CreateContextAsync();
        return await SetProbeAsync(db, deviceId, enabled);
    }, logger, mapError: MapError);

    private async Task<ServiceResult> SetProbeAsync(CloneDeployDbContext db, int deviceId, bool enabled)
    {
        if (!await CanEditAsync() || !await access.AllowedAsync(Constants.Permissions.DeviceView)) return ServiceResult.Fail(Forbidden);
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
    }

    public Task<ServiceResult<List<MonitoringOption>>> ProbesAsync() => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult<List<MonitoringOption>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var devices = DeviceGroupMembershipQuery.AllDevices(db);
        return ServiceResult<List<MonitoringOption>>.Ok(await devices.Where(d => db.Set<NetworkProbe>().Any(p => p.DeviceId == d.Id))
            .OrderBy(d => d.Name).Select(d => new MonitoringOption(d.Id, d.Name)).ToListAsync());
    }, logger);

    public async Task<bool> CanBindSnmpAsync() => await CanEditAsync() && await access.AllowedAsync(Constants.Permissions.AdminOnly);

    public Task<ServiceResult<List<MonitoringOption>>> ServiceCredentialsAsync() => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanBindSnmpAsync()) return ServiceResult<List<MonitoringOption>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        return ServiceResult<List<MonitoringOption>>.Ok(await db.ManagedCredentials.OrderBy(c => c.Name)
            .Select(c => new MonitoringOption(c.Id, c.Name)).ToListAsync());
    }, logger);

    public Task<ServiceResult<List<MonitoringOption>>> SnmpCredentialsAsync() => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanBindSnmpAsync()) return ServiceResult<List<MonitoringOption>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        return ServiceResult<List<MonitoringOption>>.Ok(await db.ManagedCredentials.IgnoreQueryFilters()
            .Where(c => c.Kind == CredentialKind.SnmpV2c || c.Kind == CredentialKind.SnmpV3)
            .OrderBy(c => c.Name).Select(c => new MonitoringOption(c.Id, c.Name)).ToListAsync());
    }, logger);

    public Task<ServiceResult<List<NetworkEdit>>> TemplateDevicesAsync(string? query, CancellationToken token) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanBindSnmpAsync()) return ServiceResult<List<NetworkEdit>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var devices = db.Set<NetworkTarget>().Where(t => !t.IsService && t.SnmpCredentialId != null);
        if (!string.IsNullOrWhiteSpace(query)) devices = devices.Where(t => EF.Functions.ILike(t.Name, "%" + query + "%"));
        return ServiceResult<List<NetworkEdit>>.Ok(await devices.OrderBy(t => t.Name).Take(50)
            .Select(t => new NetworkEdit { Id = t.Id, Revision = t.Revision, Name = t.Name }).ToListAsync(token));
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
        if (await db.Set<NetworkTarget>().AnyAsync(t => t.SnmpTemplateId == id) || await db.Set<MonitoringProfile>().AnyAsync(p => p.DefaultTemplateId == id)) return ServiceResult.Fail("Monitoring.TemplateInUse");
        db.Remove(item);
        return await CommitAsync(db, item, item.Name, AuditType.Delete, new { id });
    }, logger, mapError: MapError);

    // Use the normal scheduler and inventory pipeline. Preserve the device interval while an explicit check takes over.
    private static bool SyncPing(NetworkTarget target)
    {
        if (target.IsService) return false;
        var automatic = target.Profiles.SingleOrDefault(p => p.Monitors.Any(m => m.AutomaticPing));
        var needed = DeviceAvailability.UsesPing(target.AvailabilityCheckId) &&
            !target.Profiles.Any(p => p.Enabled && p.Network && p.Monitors.Any(m =>
                m.Type == MonitorType.Ping && !m.AutomaticPing && (p.DirectCheckId != null || !target.ExcludedChecks.Contains(m.Id))));
        if (automatic == null)
        {
            if (!needed) return false;
            var ping = new MonitorDefinition
            {
                AutomaticPing = true, Local = true, Name = "Ping", Revision = Guid.NewGuid(),
                Type = MonitorType.Ping, SampleSeconds = 60,
                SettingsJson = MonitorCatalog.Encode(new NetworkSettings { TimeoutSeconds = 3, Retries = 1, Severity = MonitorSeverity.Critical })
            };
            target.Profiles.Add(new MonitoringProfile
            {
                Name = $"Ping {Guid.NewGuid():N}", Network = true, Enabled = true, Revision = Guid.NewGuid(),
                DirectCheck = ping, Monitors = [ping]
            });
            return true;
        }
        if (automatic.Enabled == needed) return false;
        automatic.Enabled = needed;
        automatic.Revision = Guid.NewGuid();
        automatic.Monitors.Single().Revision = Guid.NewGuid();
        return true;
    }

    private static bool SyncSnmp(NetworkTarget target, int? interval = null)
    {
        if (target.IsService) return false;
        var automatic = target.Profiles.SingleOrDefault(p => p.Monitors.Any(m => m.AutomaticSnmp));
        var collect = target.SnmpCredentialId != null && !target.Profiles.Any(p => p.Enabled && p.Network &&
            p.Monitors.Any(m => m.Type == MonitorType.SnmpSystem && !m.AutomaticSnmp &&
                (p.DirectCheckId != null || !target.ExcludedChecks.Contains(m.Id))));
        if (automatic == null)
        {
            if (!collect) return false;
            var monitor = new MonitorDefinition
            {
                AutomaticSnmp = true, Local = true, Name = "SNMP system", Revision = Guid.NewGuid(),
                Type = MonitorType.SnmpSystem, SampleSeconds = interval ?? 300,
                SettingsJson = MonitorCatalog.Encode(new NetworkSettings { Port = 161, TimeoutSeconds = 15, Retries = 1 })
            };
            target.Profiles.Add(new MonitoringProfile
            {
                Name = $"SNMP {Guid.NewGuid():N}", Network = true, Enabled = true, Revision = Guid.NewGuid(),
                DirectCheck = monitor, Monitors = [monitor]
            });
            return true;
        }

        var check = automatic.Monitors.Single();
        if (automatic.Enabled == collect && (interval == null || interval == check.SampleSeconds)) return false;
        automatic.Enabled = collect;
        automatic.Revision = Guid.NewGuid();
        check.SampleSeconds = interval ?? check.SampleSeconds;
        check.Revision = Guid.NewGuid();
        return true;
    }

    public Task<ServiceResult> SaveTargetAsync(NetworkEdit input) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        if (input.IsService && input.ServiceCheck is { Type: MonitorType.Internet } internet)
        {
            if (internet.ReadSettings() is not NetworkSettings { Internet: { } options } || !options.Valid())
                return ServiceResult.Fail("Monitoring.InvalidInternet");
            input.Address = options.Destinations[0];
        }
        var dns = input.IsService && input.ServiceCheck is { Type: MonitorType.Dns } query
            ? (query.ReadSettings() as NetworkSettings)?.Dns : null;
        var validAddress = dns?.ValidName(input.Address?.Trim()) ?? NetworkSettings.ValidHost(input.Address?.Trim());
        if (!System.Enum.IsDefined(input.DeviceType) || !ValidText(input.Name, input.Description) || !validAddress)
            return ServiceResult.Fail("Monitoring.InvalidAddress");
        await using var db = await factory.CreateContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        var target = input.Id == 0 ? new NetworkTarget() : await db.Set<NetworkTarget>().Include(t => t.Profiles).ThenInclude(p => p.Monitors)
            .SingleOrDefaultAsync(t => t.Id == input.Id);
        if (target == null || target.Revision != input.Revision) return ServiceResult.Fail(Conflict);
        if (input.Id != 0 && input.IsService != target.IsService) return ServiceResult.Fail(Conflict);
        var profiles = input.Profiles.Select(p => p.Id).Distinct().ToArray();
        var existing = target.Profiles.Where(p => p.DirectCheckId == null).Select(p => p.Id).ToHashSet();
        if (profiles.Length > 1 && !existing.SetEquals(profiles) ||
            profiles.Length != 1 && (input.Inherit != NetworkInheritance.None || input.ExcludedChecks.Length != 0) ||
            (input.Inherit & ~NetworkInheritance.All) != 0)
            return ServiceResult.Fail("Monitoring.SingleProfile");
        var named = await db.Set<MonitoringProfile>().Where(p => p.Network && p.DirectCheckId == null && profiles.Contains(p.Id))
            .Include(p => p.Monitors).ToListAsync();
        if (named.Count != profiles.Length) return ServiceResult.Fail("Monitoring.TargetProfileUnavailable");
        if (named.Count == 1)
        {
            var profile = named[0];
            if (input.Inherit.HasFlag(NetworkInheritance.DeviceType)) input.DeviceType = ReadDeviceType(profile.DefaultDeviceType ?? NetworkDeviceType.Generic);
            if (input.Inherit.HasFlag(NetworkInheritance.Template)) input.SnmpTemplateId = profile.DefaultTemplateId;
            if (input.Inherit.HasFlag(NetworkInheritance.Credential)) input.SnmpCredentialId = profile.DefaultCredentialId;
            if (input.Inherit.HasFlag(NetworkInheritance.Port)) input.SnmpPort = profile.DefaultPort ?? 161;
            if (input.ExcludedChecks.Except(profile.Monitors.Select(m => m.Id)).Any()) return ServiceResult.Fail(Conflict);
        }
        if ((target.ServiceCredentialId != null || input.ServiceCredentialId != null) && !await CanBindSnmpAsync())
            return ServiceResult.Fail(Forbidden);
        if (input.ServiceCredentialId is int serviceId)
        {
            if (!input.IsService || input.ServiceCheck is not { } service ||
                service.ReadSettings() is not NetworkSettings options || !options.CanUseAccess(service.Type) ||
                !await db.ManagedCredentials.AnyAsync(c => c.Id == serviceId))
                return ServiceResult.Fail("Monitoring.InvalidServiceAccess");
        }
        else if (input.IsService && input.ServiceCheck is { } candidate &&
            candidate.ReadSettings() is NetworkSettings config && config.NeedsAccess(candidate.Type))
            return ServiceResult.Fail("Monitoring.InvalidServiceAccess");
        var bindingChanged = target.ServiceCredentialId != input.ServiceCredentialId || target.SnmpCredentialId != input.SnmpCredentialId || target.SnmpPort != input.SnmpPort;
        if ((bindingChanged || target.SnmpTemplateId != input.SnmpTemplateId || target.SnmpCredentialId != null &&
            (target.Address != input.Address!.Trim() || target.ProbeId != input.ProbeId)) && !await CanBindSnmpAsync())
            return ServiceResult.Fail(Forbidden);
        if (input.SnmpTemplateId is int template && (input.SnmpCredentialId == null ||
            !await db.Set<SnmpTemplate>().AnyAsync(t => t.Id == template))) return ServiceResult.Fail("Monitoring.InvalidTemplate");
        if (input.SnmpCredentialId != null && input.SnmpIntervalSeconds is < 30 or > 3600 ||
            input.SnmpPort is < 1 or > 65535 || input.SnmpCredentialId is int credential &&
            !await db.ManagedCredentials.IgnoreQueryFilters().AnyAsync(c => c.Id == credential &&
                (c.Kind == CredentialKind.SnmpV2c || c.Kind == CredentialKind.SnmpV3)))
            return ServiceResult.Fail("Monitoring.InvalidSnmpTarget");
        if (input.ProbeId is int probe && !await DeviceGroupMembershipQuery.AllDevices(db)
                .AnyAsync(d => d.Id == probe && db.Set<NetworkProbe>().Any(p => p.DeviceId == d.Id)))
            return ServiceResult.Fail("Monitoring.TargetProbeUnavailable");
        var checkIds = new HashSet<int>();
        var replacements = new Dictionary<int, int>();
        var resolved = input.IsService ? await ServiceCheckAsync(db, target, input, checkIds) :
            await ResolveChecksAsync(db, input.Checks, checkIds, target.Profiles.Where(p => p.DirectCheckId != null).Select(p => p.Id).ToArray(), target.Id, replacements);
        if (!resolved.Success) return resolved;
        if (!input.IsService && await db.Set<MonitorDefinition>().AnyAsync(m => (m.ServiceOnly || m.AutomaticSnmp || m.AutomaticPing) && checkIds.Contains(m.Id)))
            return ServiceResult.Fail("Monitoring.InvalidTargets");
        var checks = checkIds.ToArray();
        var direct = await DirectAsync(db, checks, true);
        if (direct == null) return ServiceResult.Fail("Monitoring.InvalidTargets");
        if (input.IsService) input.AvailabilityCheckId = null;
        if (input.AvailabilityCheckId == DeviceAvailability.SnmpOnly && input.SnmpCredentialId == null)
            return ServiceResult.Fail("Monitoring.InvalidSnmpTarget");
        if (input.Enabled && profiles.Length + checks.Length == 0 && input.SnmpCredentialId == null &&
            !DeviceAvailability.UsesPing(input.AvailabilityCheckId))
            return ServiceResult.Fail("Monitoring.TargetProfileRequired");
        var changed = bindingChanged || input.Id == 0 || target.Address != input.Address!.Trim() || target.Enabled != input.Enabled ||
            target.ProbeId != input.ProbeId;
        // The worker reconciles individual check additions and removals. Keep unaffected checks' state and incidents.
        if (changed) target.CheckRevision = Guid.NewGuid();
        var automatic = target.Profiles.SingleOrDefault(p => p.Monitors.Any(m => m.AutomaticSnmp));
        var pingProfile = target.Profiles.SingleOrDefault(p => p.Monitors.Any(m => m.AutomaticPing));
        target.Profiles = named;
        target.IsService = input.IsService;
        target.Inherit = input.Inherit;
        target.ExcludedChecks = input.ExcludedChecks.Distinct().ToArray();
        target.Profiles.AddRange(direct);
        target.AvailabilityCheckId = input.AvailabilityCheckId;
        target.OfflineAlerts = input.OfflineAlerts;
        if (input.AvailabilityCheckId is int selected && selected is not (DeviceAvailability.None or
            DeviceAvailability.Automatic or DeviceAvailability.PingOnly or DeviceAvailability.SnmpOnly))
        {
            var id = replacements.GetValueOrDefault(selected, selected);
            if (input.IsService || !target.Profiles.Any(p => p.Enabled &&
                (p.DirectCheckId != null || !target.ExcludedChecks.Contains(id)) &&
                p.Monitors.Any(m => m.Id == id && NetworkDependencies.IsAvailability(m.Type))))
                return ServiceResult.Fail("Monitoring.InvalidTargets");
            target.AvailabilityCheckId = id;
        }
        if (input.Enabled && input.SnmpCredentialId == null && target.Profiles.Any(p => p.Monitors.Any(m =>
                (p.DirectCheckId != null || !target.ExcludedChecks.Contains(m.Id)) && m.Type is MonitorType.SnmpSystem or MonitorType.SnmpValue)))
            return ServiceResult.Fail("Monitoring.InvalidSnmpTarget");
        target.SnmpTemplateId = input.SnmpTemplateId;
        target.ServiceCredentialId = input.ServiceCredentialId;
        target.SnmpCredentialId = input.SnmpCredentialId;
        target.SnmpPort = input.SnmpPort;
        target.DeviceType = input.DeviceType;
        target.Name = input.Name.Trim();
        target.Address = input.Address!.Trim();
        target.Description = input.Description;
        target.Enabled = input.Enabled;
        target.ProbeId = input.ProbeId;
        target.Revision = Guid.NewGuid();
        if (automatic != null) target.Profiles.Add(automatic);
        if (pingProfile != null) target.Profiles.Add(pingProfile);
        SyncPing(target);
        SyncSnmp(target, input.SnmpIntervalSeconds);
        if (input.Id == 0) db.Add(target);
        var saved = await CommitAsync(db, target, target.Name, input.Id == 0 ? AuditType.Create : AuditType.Update,
            new { target.AvailabilityCheckId, target.OfflineAlerts, target.DeviceType, target.Address, target.Enabled, target.ProbeId, target.ServiceCredentialId, target.SnmpCredentialId, target.SnmpPort, target.SnmpTemplateId, target.IsService, target.Inherit, target.ExcludedChecks, checks, profiles });
        if (saved.Success) await tx.CommitAsync();
        return saved;
    }, logger, mapError: MapError);

    public Task<ServiceResult> DeleteTargetAsync(int id, Guid revision) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var item = await db.Set<NetworkTarget>().Include(n => n.Profiles).ThenInclude(p => p.Monitors).SingleOrDefaultAsync(n => n.Id == id);
        if (item == null || item.Revision != revision) return ServiceResult.Fail(Conflict);
        if (await db.Set<NetworkDependency>().AnyAsync(l => l.ParentId == id))
            return ServiceResult.Fail("Monitoring.ParentInUse");
        var owned = item.Profiles.Where(p => p.DirectCheckId != null && p.Monitors.Any(m => m.AutomaticSnmp || m.AutomaticPing || item.IsService && m.ServiceOnly))
            .Select(p => new { p.Id, Check = p.DirectCheckId!.Value }).ToArray();
        await using var tx = await db.Database.BeginTransactionAsync();
        db.Remove(item);
        var saved = await CommitAsync(db, item, item.Name, AuditType.Delete, new { id, revision });
        if (!saved.Success) return saved;
        foreach (var entry in owned)
        {
            await db.Set<MonitoringProfile>().Where(p => p.Id == entry.Id).ExecuteDeleteAsync();
            await db.Set<MonitorDefinition>().Where(m => m.Id == entry.Check && (m.ServiceOnly || m.AutomaticSnmp || m.AutomaticPing)).ExecuteDeleteAsync();
        }
        await tx.CommitAsync();
        return saved;
    }, logger, mapError: MapError);

    public Task<ServiceResult> AcceptDnsBaselineAsync(int targetId, int monitorId, DateTime checkedUtc,
        string[] answers) => AcceptBaselineAsync(targetId, monitorId, checkedUtc, answers, null);

    public Task<ServiceResult> AcceptFingerprintAsync(int targetId, int monitorId, DateTime checkedUtc,
        string fingerprint) => AcceptBaselineAsync(targetId, monitorId, checkedUtc, null, fingerprint);

    private Task<ServiceResult> AcceptBaselineAsync(int targetId, int monitorId, DateTime checkedUtc,
        string[]? answers, string? fingerprint) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await AlertLifecycle.LockAsync(db, -targetId, default);
        var now = DateTime.UtcNow;
        var current = await (from a in NetworkAssignments.Targets(db)
            join n in db.Set<NetworkTarget>() on -a.DeviceId equals n.Id
            join m in db.Set<MonitorDefinition>() on a.MonitorId equals m.Id
            join s in db.Set<NetworkCheckState>() on new { TargetId = n.Id, MonitorId = m.Id }
                equals new { s.TargetId, s.MonitorId }
            where n.Id == targetId && m.Id == monitorId &&
                s.MonitorRevision == m.Revision && s.TargetRevision == n.CheckRevision && s.CheckedUtc == checkedUtc &&
                s.CheckedUtc >= now.AddSeconds(-2 * m.SampleSeconds - 30)
            select new { Target = n, State = s, Monitor = m }).FirstOrDefaultAsync();
        if (current == null || (await NetworkDependencies.ReadAsync(db, now, default)).Blocked.Contains(-targetId) ||
            await NetworkAssignments.Unavailable(db, now).ContainsAsync(-targetId) ||
            current.Monitor.ReadSettings() is not NetworkSettings settings) return ServiceResult.Fail(Conflict);
        object audit;
        var state = current.State;
        if (fingerprint != null)
        {
            if (current.Monitor.Type is not (MonitorType.Ssh or MonitorType.CertificateExpiry) || !settings.AlertOnReplacement ||
                state.Detail != "IdentityChanged" || state.ServiceInfoJson == null || state.FingerprintBaseline == null ||
                state.FingerprintBaseline == fingerprint ||
                System.Text.Json.JsonSerializer.Deserialize<ServiceInfo>(state.ServiceInfoJson)?.Fingerprint != fingerprint)
                return ServiceResult.Fail(Conflict);
            audit = new { monitorId, checkedUtc, previousFingerprint = state.FingerprintBaseline, fingerprint };
            state.FingerprintBaseline = fingerprint;
        }
        else
        {
            if (current.Monitor.Type != MonitorType.Dns || answers == null || state.DnsAnswers == null ||
                !state.DnsAnswers.SequenceEqual(answers) || state.Detail != "DnsChanged" ||
                state.DnsBaseline == null || state.DnsBaseline.SequenceEqual(answers) ||
                settings.Dns is not { AlertOnChange: true } options || !options.Matches(answers))
                return ServiceResult.Fail(Conflict);
            audit = new { monitorId, checkedUtc, previousDnsBaseline = state.DnsBaseline, acceptedDnsBaseline = answers };
            state.DnsBaseline = state.DnsAnswers.ToArray();
        }
        if (current.State.Lease == Guid.Empty) current.State.NextUtc = now;
        var saved = await CommitAsync(db, current.Target, current.Target.Name, AuditType.Update,
            audit);
        if (saved.Success) await tx.CommitAsync();
        return saved;
    }, logger, mapError: MapError);

    private static NetworkDeviceType ReadDeviceType(NetworkDeviceType type) =>
        (int)type == 7 ? NetworkDeviceType.Generic : type;

    public Task<ServiceResult<List<NetworkRow>>> NetworkAsync(int? targetId = null, bool? services = null) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<List<NetworkRow>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var now = DateTime.UtcNow;
        var unavailable = await NetworkAssignments.Unavailable(db, now).ToHashSetAsync();
        var links = await db.Set<NetworkDependency>().AsNoTracking().ToListAsync();
        var blocked = (await NetworkDependencies.ReadAsync(db, now, default, links)).Blocked;
        var targets = await db.Set<NetworkTarget>().Where(t => (targetId == null || t.Id == targetId) && (services == null || t.IsService == services)).AsNoTracking().AsSplitQuery().Include(t => t.Profiles).ThenInclude(p => p.Monitors)
            .Include(t => t.SnmpTemplate).Include(t => t.Probe!).ThenInclude(p => p.Device).OrderBy(t => t.Name).ToListAsync();
        var states = await db.Set<NetworkCheckState>().Where(s => (targetId == null || s.TargetId == targetId) &&
            (services == null || db.Set<NetworkTarget>().Any(n => n.Id == s.TargetId && n.IsService == services))).AsNoTracking().ToDictionaryAsync(s => (s.TargetId, s.MonitorId));
        var gates = (await DeviceAvailability.GatesAsync(db, now, default, targetId)).ToDictionary(g => g.TargetId);
        var alerts = await NetworkAlertsAsync(db, targets.Select(t => t.Id).ToArray(), default);
        var result = new List<NetworkRow>();
        foreach (var t in targets)
        {
            var rows = new List<NetworkStatus>();
            var checks = t.Profiles.Where(p => t.Enabled && p.Network && p.Enabled)
                .SelectMany(p => p.Monitors.Where(m => p.DirectCheckId != null || !t.ExcludedChecks.Contains(m.Id))).Where(m => NetworkAssignments.Types.Contains(m.Type)).DistinctBy(m => m.Id);
            foreach (var m in checks.OrderBy(m => m.Name))
            {
                var s = states.GetValueOrDefault((t.Id, m.Id));
                var current = !blocked.Contains(-t.Id) && !unavailable.Contains(-t.Id) && s != null &&
                    s.TargetRevision == t.CheckRevision && s.MonitorRevision == m.Revision;
                if (!current || s?.CheckedUtc == null || s.CheckedUtc < now.AddSeconds(-2 * m.SampleSeconds - 30))
                    rows.Add(new(m.Name, null, null, null, s?.CheckedUtc));
                else rows.Add(new NetworkStatus(m.Name, s.Healthy, s.Detail, s.Milliseconds, s.CheckedUtc)
                {
                    Info = s.ServiceInfoJson == null ? null : System.Text.Json.JsonSerializer.Deserialize<ServiceInfo>(s.ServiceInfoJson),
                    FingerprintBaseline = s.FingerprintBaseline, PacketLoss = s.PacketLoss,
                    DnsAnswers = s.DnsAnswers, DnsBaseline = s.DnsBaseline,
                    CertificateDaysRemaining = s.CertificateDaysRemaining,
                    CertificateSubject = s.CertificateSubject,
                    CertificateExpiresUtc = s.CertificateExpiresUtc,
                    Destinations = s.InternetJson == null || targetId == null ? null :
                        System.Text.Json.JsonSerializer.Deserialize<InternetDestination[]>(s.InternetJson)
                });
                rows[^1] = rows[^1] with { MonitorId = m.Id, AutomaticSnmp = m.AutomaticSnmp, AutomaticPing = m.AutomaticPing,
                    // While leased, NextUtc is the lease expiry rather than a scheduled check.
                    NextCheckUtc = current && s?.Lease == Guid.Empty ? s.NextUtc : null,
                    Settings = targetId != null ? (NetworkSettings)m.ReadSettings() : null, Interval = m.SampleSeconds, Sources = t.Profiles.Where(p => p.Enabled && (p.DirectCheckId != null || !t.ExcludedChecks.Contains(m.Id)) && p.Monitors.Any(x => x.Id == m.Id)).Select(p => p.DirectCheckId != null ? null : p.Name).ToList() };
                if (s?.SnmpSystemJson != null && s.TargetRevision == t.CheckRevision && s.MonitorRevision == m.Revision)
                    rows[^1] = rows[^1] with { SystemInfo = System.Text.Json.JsonSerializer.Deserialize<SnmpSystemInfo>(s.SnmpSystemJson),
                        Hardware = s.HardwareJson == null ? null : System.Text.Json.JsonSerializer.Deserialize<SnmpHardware>(s.HardwareJson),
                        SnmpCollectedUtc = s.SnmpCollectedUtc };
            }
            var availability = DeviceAvailability.Status(t.Enabled, blocked.Contains(-t.Id), unavailable.Contains(-t.Id),
                gates.GetValueOrDefault(t.Id), rows.Select(r => r.Healthy));
            var health = TargetHealth(availability, rows.Select(r => HealthResult(r.AutomaticSnmp, r.Healthy)), alerts.GetValueOrDefault(-t.Id));
            result.Add(new(new NetworkEdit
            {
                Plan = targetId != null && t.SnmpTemplate != null ? System.Text.Json.JsonSerializer.Deserialize<SnmpHardwarePlan>(t.SnmpTemplate.PlanJson) : null,
                AvailabilityCheckId = t.AvailabilityCheckId, OfflineAlerts = t.OfflineAlerts, IsService = t.IsService, ServiceCheck = t.IsService ? t.Profiles.SelectMany(p => p.Monitors).Single() : null,
                SnmpIntervalSeconds = t.Profiles.SelectMany(p => p.Monitors).FirstOrDefault(m => m.AutomaticSnmp)?.SampleSeconds ?? 300,
                Inherit = t.Inherit, ExcludedChecks = t.ExcludedChecks,
                ServiceCredentialId = t.ServiceCredentialId, SnmpTemplateId = t.SnmpTemplateId, SnmpCredentialId = t.SnmpCredentialId, SnmpPort = t.SnmpPort,
                Id = t.Id, Name = t.Name, DeviceType = ReadDeviceType(t.DeviceType), Revision = t.Revision, Description = t.Description, Address = t.Address,
                Enabled = t.Enabled, ProbeId = t.ProbeId,
                Checks = t.IsService ? [] : t.Profiles.Where(p => p.DirectCheckId != null).SelectMany(p => p.Monitors).Where(m => !m.AutomaticSnmp && !m.AutomaticPing).Select(m => new MonitoringOption(m.Id, m.Name) { Definition = m, Snmp = m.Type is MonitorType.SnmpSystem or MonitorType.SnmpValue }).ToList(),
                Profiles = t.Profiles.Where(p => p.DirectCheckId == null).OrderBy(p => p.Name).Select(p => new MonitoringOption(p.Id, p.Name) { Snmp = p.Monitors.Any(m => m.Type is MonitorType.SnmpSystem or MonitorType.SnmpValue) }).ToList()
            }, t.Probe?.Device.Name, health, rows, availability));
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
        await AddImpactAsync(db, active);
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
        var service = await db.Set<NetworkTarget>().Where(t => t.Id == id && t.IsService)
            .SelectMany(t => t.Profiles).SelectMany(p => p.Monitors).AsNoTracking().FirstOrDefaultAsync();
        if (service != null && (!NetworkEdit.SupportsServiceHistory(service.Type) ||
            service.ReadSettings() is not NetworkSettings { TrackLatency: true }))
            return ServiceResult<NetworkHistory>.Ok(new(start, end, []));
        var seconds = Math.Max(10, hours * 10);
        var data = from s in db.Set<NetworkSample>()
                   join n in db.Set<NetworkTarget>() on s.TargetId equals n.Id
                   join m in db.Set<MonitorDefinition>() on s.MonitorId equals m.Id
                   where s.TargetId == id && s.TargetRevision == n.CheckRevision && s.MonitorRevision == m.Revision &&
                       (s.TemplateMetric == null || n.SnmpTemplateId != null &&
                            s.TemplateMetric.StartsWith(n.SnmpTemplateId.Value.ToString() + ":")) &&
                       // Earlier NTP samples contain only response time, never clock offset.
                       (m.Type != MonitorType.Ntp || s.Reading != null) &&
                       s.AtUtc >= start && s.AtUtc <= end
                   select new { s.AtUtc, s.PacketLoss,
                       Sample = s.PacketLoss == 100 ? (double?)null : s.Reading ?? s.Milliseconds,
                       m.Id, Name = s.MetricName ?? m.Name, Type = s.TemplateMetric != null ? MonitorType.SnmpValue : m.Type,
                       s.TemplateMetric, s.MetricUnit, m.SampleSeconds };
        var buckets = await data.GroupBy(x => new { x.Id, x.Name, x.Type, x.SampleSeconds, x.TemplateMetric, x.MetricUnit,
            Bucket = Math.Floor((x.AtUtc - start).TotalSeconds / seconds) }).Select(g => new
            {
                g.Key.Id, g.Key.Name, g.Key.Type, g.Key.SampleSeconds, g.Key.TemplateMetric, g.Key.MetricUnit, At = g.Max(x => x.AtUtc),
                Average = g.Average(x => x.Sample), Min = g.Min(x => x.Sample),
                Max = g.Max(x => x.Sample), Count = g.Count(x => x.Sample != null),
                Loss = g.Average(x => x.PacketLoss), MinLoss = g.Min(x => x.PacketLoss),
                MaxLoss = g.Max(x => x.PacketLoss), LossCount = g.Count(x => x.PacketLoss != null)
            }).ToListAsync();
        var ids = buckets.Where(x => x.Type == MonitorType.SnmpValue && x.TemplateMetric == null).Select(x => x.Id).Distinct().ToArray();
        var units = ids.Length == 0 ? new Dictionary<int, string>() : (await db.Set<MonitorDefinition>().AsNoTracking()
            .Where(m => ids.Contains(m.Id) && m.Type == MonitorType.SnmpValue).ToListAsync())
            .ToDictionary(m => m.Id, m => ((NetworkSettings)m.ReadSettings()).Metric!.Unit);
        var series = buckets.GroupBy(x => new { x.Id, x.Name, x.Type, x.SampleSeconds, x.TemplateMetric, x.MetricUnit }).Select(g =>
            new MonitorSeries(g.Key.Id, g.Key.Name, g.Key.Type, Math.Max(seconds, g.Key.SampleSeconds),
                g.OrderBy(x => x.At).Select(x => new MetricPoint(x.At, x.Average, x.Min, x.Max, x.Count)).ToList(), g.Key.Type == MonitorType.Ntp ? "ms" : g.Key.MetricUnit ?? units.GetValueOrDefault(g.Key.Id))).ToList();
        foreach (var group in buckets.Where(x => (x.Type == MonitorType.Internet || x.Type == MonitorType.Ping) && x.LossCount > 0)
            .GroupBy(x => new { x.Id, x.Name, x.Type, x.SampleSeconds }))
        {
            series.Add(new MonitorSeries(group.Key.Id, group.Key.Name, group.Key.Type, Math.Max(seconds, group.Key.SampleSeconds),
                group.OrderBy(x => x.At).Select(x => new MetricPoint(x.At, x.Loss, x.MinLoss, x.MaxLoss, x.LossCount)).ToList(), "%"));
        }
        return ServiceResult<NetworkHistory>.Ok(new(start, end, series));
    }, logger);
}
