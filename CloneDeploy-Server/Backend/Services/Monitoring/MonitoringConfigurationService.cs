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

        var os = PolicyPlatformRules.Name(platform);
        return await LoadAsync(db, Assigned(db, deviceId, platform).ForPlatforms(platform)
            .Where(m => m.Type != MonitorType.DeviceOffline), deviceId, os, ct);
    }

    // Script bodies stay out of the size-limited check-in response. Resolve the platform from the
    // authenticated device and require a current assignment for this exact monitor revision.
    public async Task<MonitorScript?> ScriptAsync(int deviceId, int monitorId, Guid revision, CancellationToken ct)
    {
        await using var db = await factory.CreateContextAsync();
        var os = await DeviceGroupMembershipQuery.AllDevices(db).Where(d => d.Id == deviceId)
            .Select(d => d.AgentPlatform).SingleOrDefaultAsync(ct);
        if (os == null || PolicyPlatformRules.Parse(os) == PolicyPlatforms.None) return null;
        var query = AgentDefinitions(db, deviceId, os)
            .Where(m => m.Id == monitorId && m.Revision == revision && m.Type == MonitorType.Script);
        var script = await (from m in query
                            join s in MonitorScripts.Available(db) on
                                (os == AgentPlatform.Windows ? m.WindowsScriptId :
                                 os == AgentPlatform.MacOS ? m.MacScriptId : m.LinuxScriptId) equals s.Id
                            select new MonitorScript(s.ScriptType, s.ScriptContents!, s.Arguments, s.WorkingDirectory))
            .SingleOrDefaultAsync(ct);
        return script != null && (PolicyPlatformRules.Script(script.Runtime, false) & PolicyPlatformRules.Parse(os)) != 0
            ? script : null;
    }

    private static IQueryable<MonitorDefinition> Assigned(CloneDeployDbContext db, int deviceId, PolicyPlatforms platform)
    {
        var memberships = DeviceGroupMembershipQuery.ForDevice(db, deviceId).Select(g => g.Id);
        var profiles = db.Set<MonitoringProfile>().Where(p => !p.Network && p.Enabled && (p.Platforms & platform) != 0 &&
            (p.Devices.Any(d => d.Id == deviceId) || p.Groups.Any(g => memberships.Contains(g.Id))));
        // A reusable monitor may be assigned through several profiles or groups.
        var ids = profiles.SelectMany(p => p.Monitors).Select(m => m.Id);
        return db.Set<MonitorDefinition>().AsNoTracking().Where(m => ids.Contains(m.Id));
    }

    internal static IQueryable<MonitorDefinition> AgentDefinitions(CloneDeployDbContext db, int deviceId, string os,
        bool checks = true, bool security = true, bool logs = true, bool detections = true)
    {
        var types = MonitorCatalog.Entries.Where(x => (checks ? x.AgentCheck : x.SupportsHistory) &&
                (security || x.Category != MonitorCategory.Security) && (logs || x.Category != MonitorCategory.Logs) &&
                (detections || x.Type is < MonitorType.ServicesChanged or > MonitorType.SecurityWeb) &&
                (logs || x.Type is not (MonitorType.SecurityEvent or MonitorType.SecurityJournal or MonitorType.SecurityWeb)) &&
                x.Platforms.Contains(os))
            .Select(x => x.Type).ToArray();
        var platform = PolicyPlatformRules.Parse(os);
        return Assigned(db, deviceId, platform).ForPlatforms(platform).Where(m => types.Contains(m.Type));
    }

    internal static Task<MonitoringConfiguration> AgentAsync(CloneDeployDbContext db, int deviceId,
        string os, CancellationToken ct, bool checks = true, bool security = true, bool logs = true, bool detections = true) =>
        LoadAsync(db, AgentDefinitions(db, deviceId, os, checks, security, logs, detections), deviceId, os, ct);

    private static async Task<MonitoringConfiguration> LoadAsync(CloneDeployDbContext db, IQueryable<MonitorDefinition> definitions,
        int deviceId, string os, CancellationToken ct)
    {
        var rules = await definitions.AsNoTracking().OrderBy(m => m.Id).Select(m => new
        {
            Definition = m,
            Active = db.Set<ActiveMonitorAlert>().Where(a => a.DeviceId == deviceId && a.MonitorId == m.Id && a.Revision == m.Revision)
                .Select(a => (MonitorSeverity?)a.Severity).FirstOrDefault()
        }).Take(257).ToListAsync(ct);
        if (rules.Count > 256) throw new InvalidDataException("More than 256 monitoring rules assigned to one agent.");
        var accepted = new Dictionary<(int, Guid), string>();
        if (rules.Any(r => MonitorCatalog.Get(r.Definition.Type).HasBaseline))
        {
            var revisions = rules.Where(r => MonitorCatalog.Get(r.Definition.Type).HasBaseline)
                .Select(r => r.Definition.Revision).ToArray();
            var hashes = await db.Set<MonitorIncident>().Where(a => a.DeviceId == deviceId &&
                    a.BaselineAcceptedUtc != null && revisions.Contains(a.Revision))
                .GroupBy(a => new { a.MonitorId, a.Revision })
                .Select(g => new { g.Key.MonitorId, g.Key.Revision,
                    Hash = g.OrderByDescending(a => a.BaselineAcceptedUtc).Select(a => a.FileHash).First() }).ToListAsync(ct);
            foreach (var h in hashes) accepted[(h.MonitorId, h.Revision)] = h.Hash!;
        }
        var result = new List<AgentMonitor>();
        foreach (var r in rules)
        {
            var m = r.Definition;
            if (!MonitorCatalog.Get(m.Type).Platforms.Contains(os)) continue;
            result.Add(m.ToAgent() with { Active = r.Active, AcceptedHash = accepted.GetValueOrDefault((m.Id, m.Revision)) });
        }
        return new(result);
    }
}
