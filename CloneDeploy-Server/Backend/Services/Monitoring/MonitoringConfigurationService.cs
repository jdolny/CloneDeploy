using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed class MonitoringConfigurationService(ICloneDeployDbFactory factory)
{
    public async Task<MonitoringConfiguration> ForDeviceAsync(int deviceId, CancellationToken ct)
    {
        await using var db = await factory.CreateContextAsync();
        var platform = PolicyPlatformRules.Parse(await DeviceGroupMembershipQuery.AllDevices(db)
            .Where(d => d.Id == deviceId).Select(d => d.AgentPlatform).SingleOrDefaultAsync(ct));
        if (platform == PolicyPlatforms.None) return new([]);

        var definitions = await Assigned(db, deviceId, platform).Where(m => m.Type != MonitorType.DeviceOffline).OrderBy(m => m.Id).ToListAsync(ct);
        var os = PolicyPlatformRules.Name(platform);
        return new(definitions.Where(m => MonitorCatalog.Get(m.Type).Platforms.Contains(os))
            .Select(m => m.ToAgent()).ToArray());
    }

    private static IQueryable<MonitorDefinition> Assigned(CloneDeployDbContext db, int deviceId, PolicyPlatforms platform)
    {
        var memberships = DeviceGroupMembershipQuery.ForDevice(db, deviceId).Select(g => g.Id);
        var profiles = db.Set<MonitoringProfile>().Where(p => p.Enabled && (p.Platforms & platform) != 0 &&
            (p.Devices.Any(d => d.Id == deviceId) || p.Groups.Any(g => memberships.Contains(g.Id))));
        // A reusable monitor may be assigned through several profiles or groups.
        var ids = profiles.SelectMany(p => p.Monitors).Select(m => m.Id);
        return db.Set<MonitorDefinition>().AsNoTracking().Where(m => ids.Contains(m.Id));
    }

    internal static IQueryable<MonitorDefinition> PerformanceDefinitions(CloneDeployDbContext db, int deviceId, string os)
    {
        var types = MonitorCatalog.Entries.Where(x => x.Category == MonitorCategory.Performance && x.Platforms.Contains(os))
            .Select(x => x.Type).ToArray();
        return Assigned(db, deviceId, PolicyPlatformRules.Parse(os)).Where(m => types.Contains(m.Type));
    }

    // Project only the supported rules and open alert levels in one check-in query.
    internal static async Task<MonitoringConfiguration> PerformanceAsync(CloneDeployDbContext db, int deviceId,
        string os, CancellationToken ct)
    {
        var rules = await PerformanceDefinitions(db, deviceId, os)
            .OrderBy(m => m.Id).Select(m => new
            {
                Definition = m,
                Active = db.Set<ActiveMonitorAlert>().Where(a => a.DeviceId == deviceId && a.MonitorId == m.Id && a.Revision == m.Revision)
                    .Select(a => (MonitorSeverity?)a.Severity).FirstOrDefault()
            }).Take(257).ToListAsync(ct);
        if (rules.Count > 256) throw new InvalidDataException("More than 256 performance rules assigned to one agent.");
        return new(rules.Select(r => r.Definition.ToAgent() with { Active = r.Active }).ToArray());
    }
}
