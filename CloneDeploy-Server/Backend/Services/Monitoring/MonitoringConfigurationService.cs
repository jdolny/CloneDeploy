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

        var memberships = DeviceGroupMembershipQuery.ForDevice(db, deviceId).Select(g => g.Id);
        var profiles = db.Set<MonitoringProfile>().Where(p => p.Enabled && (p.Platforms & platform) != 0 &&
            (p.Devices.Any(d => d.Id == deviceId) || p.Groups.Any(g => memberships.Contains(g.Id))));
        // A reusable monitor may be assigned through several profiles or groups.
        var ids = profiles.SelectMany(p => p.Monitors).Select(m => m.Id);
        var definitions = await db.Set<MonitorDefinition>().AsNoTracking().Where(m => ids.Contains(m.Id))
            .OrderBy(m => m.Id).ToListAsync(ct);
        var os = PolicyPlatformRules.Name(platform);
        return new(definitions.Where(m => MonitorCatalog.Get(m.Type).Platforms.Contains(os))
            .Select(m => m.ToAgent()).ToArray());
    }
}
