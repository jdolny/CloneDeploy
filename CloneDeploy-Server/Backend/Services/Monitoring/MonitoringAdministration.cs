using System.Security.Claims;
using CloneDeploy_Agent.Contracts;
using System.Text.Json;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CloneDeploy_Server.Backend.Services;

public enum MonitoringTarget { Monitor, Group, Device, Profile, RecipientGroup, NetworkMonitor, NetworkProfile, DeviceProfile, NetworkDevice, Service }
public sealed record MonitoringOption(int Id, string Name)
{
    public string? Source { get; init; }
    public MonitorDefinition? Definition { get; init; }
    public MonitorDefinition? Draft { get; init; }
    public bool Snmp { get; init; }
}
public sealed record ProfileSummary(int Id, Guid Revision, string Name, bool Enabled, PolicyPlatforms Platforms,
    int Monitors, int Groups, int Devices, bool Network);

public sealed class ProfileEdit
{
    public NetworkDeviceType? DefaultDeviceType { get; set; }
    public int? DefaultTemplateId { get; set; }
    public int? DefaultCredentialId { get; set; }
    public int? DefaultPort { get; set; }
    public int Id { get; init; }
    public Guid Revision { get; init; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool Enabled { get; set; }
    public bool Network { get; set; }
    public PolicyPlatforms Platforms { get; set; } = PolicyPlatforms.All;
    public List<MonitoringOption> Monitors { get; init; } = [];
    public List<MonitoringOption> Groups { get; init; } = [];
    public List<MonitoringOption> Devices { get; init; } = [];

    // Start unassigned. Each check becomes a new local draft owned by the copy.
    public ProfileEdit Duplicate(bool canBindSnmp) => new()
    {
        Description = Description, Enabled = Enabled, Network = Network, Platforms = Platforms,
        DefaultDeviceType = DefaultDeviceType,
        DefaultTemplateId = canBindSnmp ? DefaultTemplateId : null,
        DefaultCredentialId = canBindSnmp ? DefaultCredentialId : null,
        DefaultPort = canBindSnmp ? DefaultPort : null,
        Monitors = Monitors.Select((option, index) =>
        {
            var draft = option.Definition!.Copy();
            draft.Id = 0;
            draft.Revision = default;
            draft.BuiltInKey = null;
            draft.Local = true;
            return option with { Id = -index - 1, Definition = null, Draft = draft };
        }).ToList()
    };
}

public sealed partial class MonitoringAdministration(ICloneDeployDbFactory factory, SharedResourceAccess access,
    ILogger<MonitoringAdministration> logger)
{
    private const string Forbidden = "SharedResource.Forbidden";
    private const string Conflict = "Monitoring.Conflict";
    private Task<bool> ViewAsync() => access.AllowedAsync(Constants.Permissions.MonitoringView);
    public async Task<bool> CanEditAsync() => await ViewAsync() && await access.AllowedAsync(Constants.Permissions.MonitoringEdit);

    public Task<ServiceResult<List<MonitorDefinition>>> MonitorsAsync() => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<List<MonitorDefinition>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        return ServiceResult<List<MonitorDefinition>>.Ok(await db.Set<MonitorDefinition>().AsNoTracking().Where(m => !m.AutomaticSnmp && !m.AutomaticPing && !m.ServiceOnly).OrderBy(m => m.Name).ToListAsync());
    }, logger);

    public Task<ServiceResult<List<ProfileSummary>>> ProfilesAsync() => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<List<ProfileSummary>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        return ServiceResult<List<ProfileSummary>>.Ok(await db.Set<MonitoringProfile>().Where(p => p.DirectCheckId == null).OrderBy(p => p.Name)
            .Select(p => new ProfileSummary(p.Id, p.Revision, p.Name, p.Enabled, p.Platforms,
                p.Monitors.Count, p.Groups.Count, p.Devices.Count, p.Network)).ToListAsync());
    }, logger);

    public Task<ServiceResult<ProfileEdit>> ProfileAsync(int id) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<ProfileEdit>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var edit = await db.Set<MonitoringProfile>().AsSplitQuery().Where(p => p.DirectCheckId == null && p.Id == id).Select(p => new ProfileEdit
        {
            Id = p.Id, Revision = p.Revision, Name = p.Name, Description = p.Description, Platforms = p.Platforms, Enabled = p.Enabled, Network = p.Network,
            DefaultDeviceType = p.DefaultDeviceType.HasValue ? ReadDeviceType(p.DefaultDeviceType.Value) : null, DefaultTemplateId = p.DefaultTemplateId, DefaultCredentialId = p.DefaultCredentialId, DefaultPort = p.DefaultPort,
            Monitors = p.Monitors.OrderBy(m => m.Name).Select(m => new MonitoringOption(m.Id, m.Name) { Definition = m }).ToList(),
            Groups = p.Groups.OrderBy(g => g.Name).Select(g => new MonitoringOption(g.Id, g.Name)).ToList(),
            Devices = p.Devices.OrderBy(d => d.Name).Select(d => new MonitoringOption(d.Id, d.Name)).ToList()
        }).SingleOrDefaultAsync();
        return edit == null ? ServiceResult<ProfileEdit>.Fail(Conflict) : ServiceResult<ProfileEdit>.Ok(edit);
    }, logger);

    public Task<ServiceResult<List<MonitoringOption>>> SearchAsync(MonitoringTarget target, string? search,
        CancellationToken ct, PolicyPlatforms platforms = PolicyPlatforms.All)
        => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult<List<MonitoringOption>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var pattern = "%" + search?.Trim() + "%";
        var supported = MonitorCatalog.Entries.Where(s => Compatible(s.Type, platforms)).Select(s => s.Type).ToArray();
        var query = target switch
        {
            MonitoringTarget.DeviceProfile => db.Set<MonitoringProfile>().Where(p => !p.Network && p.DirectCheckId == null && EF.Functions.ILike(p.Name, pattern))
                .OrderBy(p => p.Name).Select(p => new MonitoringOption(p.Id, p.Name)),
            MonitoringTarget.NetworkProfile => db.Set<MonitoringProfile>().Where(p => p.Network && p.DirectCheckId == null && EF.Functions.ILike(p.Name, pattern))
                .OrderBy(p => p.Name).Select(p => new MonitoringOption(p.Id, p.Name) { Snmp = p.Monitors.Any(m => m.Type == MonitorType.SnmpSystem || m.Type == MonitorType.SnmpValue) }),
            MonitoringTarget.NetworkMonitor => db.Set<MonitorDefinition>().Where(m => !m.Local && !m.ServiceOnly && NetworkAssignments.Types.Contains(m.Type) && EF.Functions.ILike(m.Name, pattern))
                .OrderBy(m => m.Name).Select(m => new MonitoringOption(m.Id, m.Name) { Snmp = m.Type == MonitorType.SnmpSystem || m.Type == MonitorType.SnmpValue }),
            MonitoringTarget.NetworkDevice or MonitoringTarget.Service => db.Set<NetworkTarget>()
                .Where(t => t.IsService == (target == MonitoringTarget.Service) && EF.Functions.ILike(t.Name, pattern))
                .OrderBy(t => t.Name).ThenBy(t => t.Id).Select(t => new MonitoringOption(t.Id, t.Name)),
            MonitoringTarget.Profile => db.Set<MonitoringProfile>().Where(p => p.DirectCheckId == null && EF.Functions.ILike(p.Name, pattern))
                .OrderBy(p => p.Name).Select(p => new MonitoringOption(p.Id, p.Name)),
            MonitoringTarget.RecipientGroup => db.AppUserGroups.Where(g => EF.Functions.ILike(g.Name, pattern))
                .OrderBy(g => g.Name).Select(g => new MonitoringOption(g.Id, g.Name)),
            MonitoringTarget.Device => DeviceGroupMembershipQuery.AllDevices(db).Where(d => EF.Functions.ILike(d.Name, pattern))
                .OrderBy(d => d.Name).ThenBy(d => d.Id).Select(d => new MonitoringOption(d.Id, d.Name)),
            MonitoringTarget.Group => db.DeviceGroups.Where(g => EF.Functions.ILike(g.Name, pattern))
                .OrderBy(g => g.Name).Select(g => new MonitoringOption(g.Id, g.Name)),
            _ => db.Set<MonitorDefinition>().ForPlatforms(platforms).Where(m => !m.Local && supported.Contains(m.Type) && EF.Functions.ILike(m.Name, pattern))
                .OrderBy(m => m.Name).Select(m => new MonitoringOption(m.Id, m.Name))
        };
        return ServiceResult<List<MonitoringOption>>.Ok(await query.Take(50).ToListAsync(ct));
    }, logger);

    private static bool ValidText(string name, string? description) =>
        !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 200 && description?.Length is null or <= 2000;

    public Task<ServiceResult> SaveAsync(MonitorDefinition input) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        return input.Local ? ServiceResult.Fail(Forbidden) : await SaveCheckAsync(db, input, false);
    }, logger, mapError: MapError);

    private async Task<ServiceResult> SaveCheckAsync(CloneDeployDbContext db, MonitorDefinition input, bool service)
    {
        if (!ValidText(input.Name, input.Description) || !System.Enum.IsDefined(input.Type) ||
            !System.Enum.IsDefined(input.Reporting) || input.SettingsJson is not { Length: > 0 and <= 16384 })
            return ServiceResult.Fail("Monitoring.Invalid");
        var spec = MonitorCatalog.Get(input.Type);
        if (!spec.SupportsHistory && input.Reporting != MonitorReporting.AlertsOnly)
            return ServiceResult.Fail("Monitoring.Invalid");
        if (input.SampleSeconds is < 10 or > 3600 || input.HistoryMinutes is < 1 or > 1440 ||
            input.Reporting == MonitorReporting.AlertsAndHistory && input.HistoryMinutes * 60 < input.SampleSeconds)
            return ServiceResult.Fail("Monitoring.Timing");
        MonitorSettings settings;
        try { settings = input.ReadSettings(); }
        catch (JsonException) { return ServiceResult.Fail("Monitoring.Invalid"); }
        if (settings.Validate() is { } error) return ServiceResult.Fail(error);

        var item = input.Id == 0 ? new MonitorDefinition() : await db.Set<MonitorDefinition>().FindAsync(input.Id);
        if (item == null || item.Revision != input.Revision) return ServiceResult.Fail(Conflict);
        if (input.Id != 0 && item.Local != input.Local || input.ServiceOnly != service || input.Id != 0 && item.ServiceOnly != service || item.AutomaticSnmp || input.AutomaticSnmp || item.AutomaticPing || input.AutomaticPing || item.BuiltInKey != null || input.BuiltInKey != null) return ServiceResult.Fail(Forbidden);
        if (item.Type == MonitorType.Script && !await CanDeployAsync()) return ServiceResult.Fail(Forbidden);
        if ((input.Type == MonitorType.SnmpValue || item.Type == MonitorType.SnmpValue) && !await CanBindSnmpAsync())
            return ServiceResult.Fail(Forbidden);
        if (settings is NetworkSettings options && (!options.ValidFor(input.Type) ||
            !service && (NetworkSettings.ServiceOnly(input.Type) || options.NeedsAccess(input.Type)) ||
            input.Type == MonitorType.Ping && options.MaxLossPercent != null &&
                (options.TimeoutSeconds > 10 || input.SampleSeconds < options.TimeoutSeconds * InternetSettings.Attempts)))
            return ServiceResult.Fail("Monitoring.InvalidServiceOptions");
        if (settings is NetworkSettings { Metric: { Preset: SnmpPreset.Template } mapped })
        {
            var template = await db.Set<SnmpTemplate>().FindAsync(mapped.TemplateId);
            var mapping = template == null ? null : JsonSerializer.Deserialize<SnmpHardwarePlan>(template.PlanJson)!
                .Metrics.FirstOrDefault(m => m.Key == mapped.TemplateKey);
            if (mapping == null || mapping.Indexed != !string.IsNullOrEmpty(mapped.RowIndex) || mapping.Unit != mapped.Unit)
                return ServiceResult.Fail("Monitoring.InvalidMetric");
        }
        if (settings is NetworkSettings net && (net.Metric != null) != (input.Type == MonitorType.SnmpValue))
            return ServiceResult.Fail("Monitoring.InvalidMetric");
        if (settings is NetworkSettings { Dns: not null } && input.Type != MonitorType.Dns)
            return ServiceResult.Fail("Monitoring.InvalidDns");
        if (settings is NetworkSettings internet && ((internet.Internet != null) != (input.Type == MonitorType.Internet) ||
            internet.Internet != null && input.SampleSeconds < internet.TimeoutSeconds * InternetSettings.Attempts))
            return ServiceResult.Fail("Monitoring.InvalidInternet");
        if (settings is NetworkSettings network && input.SampleSeconds < network.TimeoutSeconds)
            return ServiceResult.Fail("Monitoring.InvalidNetwork");
        if (settings is ScriptCheckSettings script)
        {
            var valid = await CheckScriptsAsync(db, input, script);
            if (!valid.Success) return valid;
        }
        else input.WindowsScriptId = input.MacScriptId = input.LinuxScriptId = null;
        if (input.Id != 0 && (item.Type != input.Type || input.Type == MonitorType.Script))
        {
            var profiles = await db.Set<MonitoringProfile>().Where(p => p.Monitors.Any(m => m.Id == input.Id))
                .Select(p => new { p.Network, p.Platforms }).Distinct().ToListAsync();
            if (profiles.Any(p => p.Network != (settings is NetworkSettings) ||
                !p.Network && !Compatible(input.Type, p.Platforms) ||
                input.Type == MonitorType.Script && (p.Platforms & input.Platforms()) == 0))
                return ServiceResult.Fail("Monitoring.PlatformMismatch");
        }
        db.Entry(item).CurrentValues.SetValues(input);
        item.SettingsJson = MonitorCatalog.Encode(settings);
        item.Name = input.Name.Trim();
        if (input.Id != 0 && await db.Set<MonitoringProfile>().SingleOrDefaultAsync(p => p.DirectCheckId == input.Id) is { } direct)
            direct.Name = DirectName(item);
        item.Revision = Guid.NewGuid();
        if (input.Id == 0) db.Add(item);
        var saved = await CommitAsync(db, item, item.Name, input.Id == 0 ? AuditType.Create : AuditType.Update, input);
        if (saved.Success && db.Database.CurrentTransaction != null) input.Id = item.Id;
        return saved;
    }

    private async Task<ServiceResult> ResolveChecksAsync(CloneDeployDbContext db, IEnumerable<MonitoringOption> options, HashSet<int> ids,
        int[] owners, int? targetId = null, Dictionary<int, int>? replacements = null)
    {
        var assigned = await db.Set<MonitoringProfile>().Where(p => owners.Contains(p.Id))
            .SelectMany(p => p.Monitors).Select(m => m.Id).ToListAsync();
        var foreign = options.Where(o => o.Id > 0 && !assigned.Contains(o.Id)).Select(o => o.Id).ToArray();
        if (foreign.Length > 0 && await db.Set<MonitorDefinition>().AnyAsync(m => foreign.Contains(m.Id) && m.Local))
            return ServiceResult.Fail(Conflict);
        foreach (var option in options)
        {
            if (option.Draft == null) { ids.Add(option.Id); continue; }
            var check = option.Draft.Copy();
            if (check.Id == 0)
            {
                if (check.Revision != Guid.Empty || option.Id > 0) return ServiceResult.Fail(Conflict);
            }
            else
            {
                if (option.Id != check.Id || !assigned.Contains(check.Id)) return ServiceResult.Fail(Conflict);
                var previous = await db.Set<MonitorDefinition>().FindAsync(check.Id);
                if (previous == null || previous.Revision != check.Revision || previous.ServiceOnly || previous.AutomaticSnmp || previous.AutomaticPing) return ServiceResult.Fail(Conflict);
                if (previous.Type == MonitorType.Script && !await CanDeployAsync() ||
                    previous.Type == MonitorType.SnmpValue && !await CanBindSnmpAsync()) return ServiceResult.Fail(Forbidden);
                if (targetId != null && previous.Type != check.Type && await db.Set<NetworkDependency>()
                    .AnyAsync(l => l.ParentId == targetId && l.MonitorId == previous.Id))
                    return ServiceResult.Fail("Monitoring.ParentInUse");
                // Legacy definitions and bulk assignments may still be shared.
                var soleOwner = previous.Local && await db.Set<MonitoringProfile>()
                    .Where(p => p.Monitors.Any(m => m.Id == previous.Id))
                    .AllAsync(p => owners.Contains(p.Id) && (p.DirectCheckId == null ||
                        p.Devices.Count + p.Groups.Count + db.Set<NetworkTarget>().Count(t => t.Profiles.Any(x => x.Id == p.Id)) == 1));
                if (!soleOwner)
                {
                    check.Id = 0;
                    check.Revision = Guid.Empty;
                    check.BuiltInKey = null;
                }
            }
            check.Local = true;
            var saved = await SaveCheckAsync(db, check, false);
            if (!saved.Success) return saved;
            if (replacements != null && option.Id != 0 && option.Id != check.Id) replacements[option.Id] = check.Id;
            if (targetId != null && option.Id > 0 && option.Id != check.Id)
                await db.Set<NetworkDependency>().Where(l => l.ParentId == targetId && l.MonitorId == option.Id)
                    .ExecuteUpdateAsync(u => u.SetProperty(l => l.MonitorId, check.Id));
            ids.Add(check.Id);
        }
        return ServiceResult.Ok();
    }

    private static bool Compatible(MonitorType type, PolicyPlatforms mask) =>
        MonitorCatalog.Get(type).Platforms.Any(os => (PolicyPlatformRules.Parse(os) & mask) != 0);

    public Task<ServiceResult> SaveAsync(ProfileEdit input) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        if (!ValidText(input.Name, input.Description) || !PolicyPlatformRules.Valid(input.Platforms))
            return ServiceResult.Fail("Monitoring.Invalid");
        if (input.Enabled && input.Monitors.Count == 0 && (!input.Network || input.DefaultCredentialId == null))
            return ServiceResult.Fail("Monitoring.MissingTargets");
        await using var db = await factory.CreateContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var item = input.Id == 0 ? new MonitoringProfile() : await db.Set<MonitoringProfile>().AsSplitQuery()
            .Include(p => p.Monitors).Include(p => p.Groups).Include(p => p.Devices).SingleOrDefaultAsync(p => p.Id == input.Id);
        if (item == null || item.Revision != input.Revision) return ServiceResult.Fail(Conflict);
        if (item.DirectCheckId != null) return ServiceResult.Fail(Forbidden);
        var selected = new HashSet<int>();
        var replacements = new Dictionary<int, int>();
        var resolved = await ResolveChecksAsync(db, input.Monitors, selected, [item.Id], replacements: replacements);
        if (!resolved.Success) return resolved;
        if (input.Id == 0) db.Add(item);
        item.Name = input.Name.Trim();
        item.Description = input.Description;
        if (input.Id != 0 && item.Network != input.Network ||
            input.Network && input.Groups.Count + input.Devices.Count != 0) return ServiceResult.Fail("Monitoring.InvalidTargets");
        item.Network = input.Network;
        item.Platforms = input.Platforms;
        item.Enabled = input.Enabled;
        item.Revision = Guid.NewGuid();
        var monitors = selected.ToArray();
        var groups = input.Groups.Select(x => x.Id).Distinct().ToArray();
        var devices = input.Devices.Select(x => x.Id).Distinct().ToArray();
        var hadScripts = item.Monitors.Any(m => m.Type == MonitorType.Script);
        item.Monitors = await db.Set<MonitorDefinition>().Where(m => !m.AutomaticSnmp && !m.AutomaticPing && !m.ServiceOnly && monitors.Contains(m.Id)).ToListAsync();
        if ((hadScripts || item.Monitors.Any(m => m.Type == MonitorType.Script)) && !await CanDeployAsync())
            return ServiceResult.Fail(Forbidden);
        if (item.Monitors.Any(m => input.Network ? !NetworkAssignments.Types.Contains(m.Type) :
            !Compatible(m.Type, item.Platforms) || m.Type == MonitorType.Script && (m.Platforms() & item.Platforms) == 0)) return ServiceResult.Fail("Monitoring.PlatformMismatch");
        item.Groups = await db.DeviceGroups.Where(g => groups.Contains(g.Id)).ToListAsync();
        item.Devices = await DeviceGroupMembershipQuery.AllDevices(db).Where(d => devices.Contains(d.Id)).ToListAsync();
        if (item.Monitors.Count != monitors.Length || item.Groups.Count != groups.Length || item.Devices.Count != devices.Length)
            return ServiceResult.Fail("Monitoring.InvalidTargets");
        var defaults = await ApplyDefaultsAsync(db, item, input, replacements);
        if (!defaults.Success) return defaults;
        var saved = await CommitAsync(db, item, item.Name, input.Id == 0 ? AuditType.Create : AuditType.Update,
            new { item.Name, item.Description, item.Enabled, item.Network, item.Platforms, monitors, groups, devices,
                item.DefaultDeviceType, item.DefaultTemplateId, item.DefaultCredentialId, item.DefaultPort });
        if (saved.Success) await tx.CommitAsync();
        return saved;
    }, logger, mapError: MapError);

    public Task<ServiceResult> DeleteAsync(bool profile, int id, Guid revision) => ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync()) return ServiceResult.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        object? item = profile ? await db.Set<MonitoringProfile>().FindAsync(id) : await db.Set<MonitorDefinition>().FindAsync(id);
        if (item == null || (Guid)db.Entry(item).Property("Revision").CurrentValue! != revision)
            return ServiceResult.Fail(Conflict);
        if (item is MonitoringProfile { DirectCheckId: not null } or MonitorDefinition { BuiltInKey: not null } or MonitorDefinition { ServiceOnly: true } or MonitorDefinition { AutomaticSnmp: true } or MonitorDefinition { AutomaticPing: true })
            return ServiceResult.Fail(Forbidden);
        if (!profile && await db.Set<MonitoringProfile>().SingleOrDefaultAsync(p => p.DirectCheckId == id) is { } direct)
        {
            if (await db.Set<MonitoringProfile>().AnyAsync(p => p.Id == direct.Id && (p.Devices.Any() || p.Groups.Any())) ||
                await db.Set<NetworkTarget>().AnyAsync(t => t.Profiles.Any(p => p.Id == direct.Id)))
                return ServiceResult.Fail("Monitoring.InUse");
            db.Remove(direct);
        }
        var name = (string)db.Entry(item).Property("Name").CurrentValue!;
        db.Remove(item);
        return await CommitAsync(db, item, name, AuditType.Delete, new { id, name });
    }, logger, mapError: MapError);

    private async Task<ServiceResult> CommitAsync(CloneDeployDbContext db, object item, string name, AuditType type, object details)
    {
        var user = await access.CurrentUserAsync();
        await using var tx = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync() : null;
        if (item is NetworkTarget target && type != AuditType.Create)
            await InvalidateAsync(db, target, type == AuditType.Delete);
        await db.SaveChangesAsync();
        db.AuditLogs.Add(new AuditLog { AppUserId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!),
            UserName = user.Identity?.Name ?? "", ObjectType = item.GetType().Name,
            ObjectId = item is NetworkProbe probe ? probe.DeviceId : (int)db.Entry(item).Property("Id").CurrentValue!, ObjectName = name, AuditType = type,
            ObjectJson = JsonSerializer.Serialize(details) });
        await db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        return ServiceResult.Ok();
    }

    private static async Task InvalidateAsync(CloneDeployDbContext db, NetworkTarget target, bool deleting)
    {
        if (!deleting && !target.IsService && db.Entry(target).Property(t => t.CheckRevision).OriginalValue == target.CheckRevision &&
            (db.Entry(target).Property(t => t.AvailabilityCheckId).OriginalValue != target.AvailabilityCheckId ||
             db.Entry(target).Property(t => t.OfflineAlerts).OriginalValue != target.OfflineAlerts))
        {
            await AlertLifecycle.LockAsync(db, -target.Id, default);
            var now = DateTime.UtcNow;
            var old = (await DeviceAvailability.GatesAsync(db, now, default, target.Id)).SingleOrDefault();
            var available = target.Profiles.Where(p => p.Enabled).SelectMany(p => p.Monitors
                .Where(m => p.DirectCheckId != null || !target.ExcludedChecks.Contains(m.Id))).ToList();
            var next = available.Where(m => target.AvailabilityCheckId switch
            {
                DeviceAvailability.SnmpOnly => m.Type == MonitorType.SnmpSystem,
                DeviceAvailability.Automatic or DeviceAvailability.PingOnly or null => m.Type == MonitorType.Ping,
                _ => m.Id == target.AvailabilityCheckId
            }).OrderBy(m => m.Id).FirstOrDefault();
            // Recheck the old and new availability sources without touching unrelated metrics or port history.
            var affected = available.Where(m => m.AutomaticSnmp).Select(m => m.Id)
                .Append(old?.MonitorId ?? 0).Append(next?.Id ?? 0).Where(id => id > 0).Distinct().ToArray();
            var modeChanged = db.Entry(target).Property(t => t.AvailabilityCheckId).OriginalValue != target.AvailabilityCheckId;
            var retire = modeChanged ? affected : new[] { old?.MonitorId ?? 0 };
            var incidents = await db.Set<MonitorIncident>().Where(a => a.DeviceId == -target.Id &&
                a.ClosedUtc == null && retire.Contains(a.MonitorId)).ToListAsync();
            foreach (var incident in incidents) await AlertLifecycle.RetireAsync(db, incident, now, default);
            var refresh = db.Set<NetworkCheckState>().Where(s => s.TargetId == target.Id && affected.Contains(s.MonitorId));
            if (modeChanged)
                await refresh.ExecuteUpdateAsync(u => u.SetProperty(s => s.Lease, Guid.Empty).SetProperty(s => s.NextUtc, now)
                    .SetProperty(s => s.Healthy, (bool?)null).SetProperty(s => s.CheckedUtc, (DateTime?)null)
                    .SetProperty(s => s.SinceUtc, (DateTime?)null));
            else if (old != null)
                await refresh.Where(s => s.MonitorId == old.MonitorId).ExecuteUpdateAsync(u => u
                    .SetProperty(s => s.Lease, Guid.Empty).SetProperty(s => s.NextUtc, now).SetProperty(s => s.SinceUtc, (DateTime?)null));
        }
        if (!deleting && db.Entry(target).Property(t => t.SnmpTemplateId).OriginalValue != target.SnmpTemplateId)
        {
            // Refresh inventory without retiring existing availability and port incidents.
            await AlertLifecycle.LockAsync(db, -target.Id, default);
            await db.Set<NetworkInterfaceSnapshot>().Where(x => x.TargetId == target.Id).ExecuteDeleteAsync();
            await db.Set<NetworkCheckState>().Where(x => x.TargetId == target.Id && x.SnmpSystemJson != null)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.HardwareJson, (string?)null)
                    .SetProperty(x => x.NextUtc, DateTime.UtcNow).SetProperty(x => x.Lease, Guid.Empty));
        }
        if (deleting || db.Entry(target).Property(t => t.CheckRevision).OriginalValue != target.CheckRevision)
        {
            await AlertLifecycle.LockAsync(db, -target.Id, default);
            var alerts = await db.Set<MonitorIncident>().Where(a => a.DeviceId == -target.Id && a.ClosedUtc == null).ToListAsync();
            foreach (var alert in alerts) await AlertLifecycle.RetireAsync(db, alert, DateTime.UtcNow, default);
        }
    }

    private static ServiceError? MapError(Exception ex) => ex switch
    {
        DbUpdateConcurrencyException => new(Conflict, []),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } => new("Monitoring.Duplicate", []),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } } => new("Monitoring.InUse", []),
        _ => null
    };
}
