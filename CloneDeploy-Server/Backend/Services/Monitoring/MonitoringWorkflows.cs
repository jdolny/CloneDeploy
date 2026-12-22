using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed partial class MonitoringAdministration
{
    private async Task<ServiceResult> ApplyDefaultsAsync(CloneDeployDbContext db, MonitoringProfile profile, ProfileEdit input, Dictionary<int, int> replacements)
    {
        var binding = profile.DefaultCredentialId != input.DefaultCredentialId ||
            profile.DefaultTemplateId != input.DefaultTemplateId || profile.DefaultPort != input.DefaultPort;
        if (!profile.Network)
            return binding || input.DefaultDeviceType != null ? ServiceResult.Fail("Monitoring.Invalid") : ServiceResult.Ok();
        if (binding && !await CanBindSnmpAsync()) return ServiceResult.Fail(Forbidden);
        if (input.DefaultDeviceType is { } kind && !System.Enum.IsDefined(kind) ||
            input.DefaultPort is < 1 or > 65535 ||
            input.DefaultTemplateId is int template && !await db.Set<SnmpTemplate>().AnyAsync(t => t.Id == template) ||
            input.DefaultCredentialId is int credential && !await db.ManagedCredentials.IgnoreQueryFilters().AnyAsync(c =>
                c.Id == credential && (c.Kind == CredentialKind.SnmpV2c || c.Kind == CredentialKind.SnmpV3)))
            return ServiceResult.Fail("Monitoring.InvalidSnmpTarget");

        profile.DefaultDeviceType = input.DefaultDeviceType;
        profile.DefaultTemplateId = input.DefaultTemplateId;
        profile.DefaultCredentialId = input.DefaultCredentialId;
        profile.DefaultPort = input.DefaultPort;
        if (profile.Id == 0) return ServiceResult.Ok();

        var devices = await db.Set<NetworkTarget>().Where(n => n.Profiles.Any(p => p.Id == profile.Id) &&
            (n.SnmpCredentialId != null || n.Inherit != NetworkInheritance.None || n.ExcludedChecks.Length > 0 || n.AvailabilityCheckId != null))
            .AsSplitQuery().Include(n => n.Profiles).ThenInclude(p => p.Monitors).OrderBy(n => n.Id).ToListAsync();
        foreach (var n in devices)
        {
            var before = (n.DeviceType, n.SnmpTemplateId, n.SnmpCredentialId, n.SnmpPort);
            if (n.Inherit.HasFlag(NetworkInheritance.DeviceType)) n.DeviceType = profile.DefaultDeviceType ?? NetworkDeviceType.Generic;
            if (n.Inherit.HasFlag(NetworkInheritance.Template)) n.SnmpTemplateId = profile.DefaultTemplateId;
            if (n.Inherit.HasFlag(NetworkInheritance.Credential)) n.SnmpCredentialId = profile.DefaultCredentialId;
            if (n.Inherit.HasFlag(NetworkInheritance.Port)) n.SnmpPort = profile.DefaultPort ?? 161;
            var previousGate = n.AvailabilityCheckId;
            if (previousGate is > 0 && replacements.TryGetValue(previousGate.Value, out var replacement))
                n.AvailabilityCheckId = replacement;
            var excluded = n.ExcludedChecks.Select(id => replacements.GetValueOrDefault(id, id)).Intersect(profile.Monitors.Select(m => m.Id)).ToArray();
            var sameExclusions = excluded.SequenceEqual(n.ExcludedChecks);
            n.ExcludedChecks = excluded;
            if (n.AvailabilityCheckId == DeviceAvailability.SnmpOnly && n.SnmpCredentialId == null)
                return ServiceResult.Fail("Monitoring.InvalidSnmpTarget");
            var pingChanged = SyncPing(n);
            if (!SyncSnmp(n) && !pingChanged && before == (n.DeviceType, n.SnmpTemplateId, n.SnmpCredentialId, n.SnmpPort) && previousGate == n.AvailabilityCheckId && sameExclusions) continue;
            if (n.SnmpCredentialId == null && (n.SnmpTemplateId != null || n.Enabled &&
                profile.Monitors.Any(m => !excluded.Contains(m.Id) && m.Type is MonitorType.SnmpSystem or MonitorType.SnmpValue)))
                return ServiceResult.Fail("Monitoring.InvalidSnmpTarget");
            if (profile.DefaultDeviceType == null) n.Inherit &= ~NetworkInheritance.DeviceType;
            if (profile.DefaultTemplateId == null) n.Inherit &= ~NetworkInheritance.Template;
            if (profile.DefaultCredentialId == null) n.Inherit &= ~NetworkInheritance.Credential;
            if (profile.DefaultPort == null) n.Inherit &= ~NetworkInheritance.Port;
            n.Revision = Guid.NewGuid();
            if (before.SnmpCredentialId != n.SnmpCredentialId || before.SnmpPort != n.SnmpPort)
                n.CheckRevision = Guid.NewGuid();
            await InvalidateAsync(db, n, false);
        }
        return ServiceResult.Ok();
    }

    private async Task<ServiceResult> ServiceCheckAsync(CloneDeployDbContext db, NetworkTarget target,
        NetworkEdit input, HashSet<int> ids)
    {
        var check = input.ServiceCheck?.Copy();
        if (check == null || check.Type is not (MonitorType.Ping or MonitorType.Http or MonitorType.TcpPort or
            MonitorType.Dns or MonitorType.CertificateExpiry or MonitorType.Internet) && !NetworkSettings.ServiceOnly(check.Type) ||
            input.Checks.Count != 0 || input.Profiles.Count != 0 || input.SnmpCredentialId != null ||
            input.SnmpTemplateId != null || input.DeviceType != NetworkDeviceType.Generic)
            return ServiceResult.Fail("Monitoring.InvalidNetwork");

        if (!NetworkEdit.SupportsServiceHistory(check.Type) && check.ReadSettings() is NetworkSettings { TrackLatency: true } settings)
        {
            settings.TrackLatency = false;
            check.SettingsJson = MonitorCatalog.Encode(settings);
        }
        var prior = target.Profiles.SelectMany(p => p.Monitors).SingleOrDefault();
        if (prior != null && (prior.Id != check.Id || prior.Revision != check.Revision)) return ServiceResult.Fail(Conflict);
        // Keep a migrated shared definition until this service actually diverges.
        if (prior != null && prior.Type == check.Type && prior.SampleSeconds == check.SampleSeconds &&
            MonitorCatalog.Encode(prior.ReadSettings()) == check.SettingsJson && (!prior.ServiceOnly || input.Name == target.Name))
        {
            ids.Add(prior.Id);
            return ServiceResult.Ok();
        }
        if (prior != null && prior.Type != check.Type && await db.Set<NetworkDependency>()
            .AnyAsync(l => l.ParentId == target.Id && l.MonitorId == prior.Id))
            return ServiceResult.Fail("Monitoring.ParentInUse");
        check.Id = prior?.ServiceOnly == true ? prior.Id : 0;
        check.Revision = check.Id == 0 ? Guid.Empty : prior!.Revision;
        check.BuiltInKey = null;
        check.ServiceOnly = true;
        check.Description = null;
        var label = input.Name.Trim();
        check.Name = "Service · " + (label.Length > 158 ? label[..158] : label);
        if (await db.Set<MonitorDefinition>().AnyAsync(m => m.Id != check.Id && m.Name == check.Name))
            check.Name += $" {Guid.NewGuid():N}";
        var saved = await SaveCheckAsync(db, check, true);
        if (!saved.Success) return saved;
        ids.Add(check.Id);
        if (prior != null && prior.Id != check.Id)
            await db.Set<NetworkDependency>().Where(l => l.ParentId == target.Id && l.MonitorId == prior.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(l => l.MonitorId, check.Id));
        return ServiceResult.Ok();
    }
}
