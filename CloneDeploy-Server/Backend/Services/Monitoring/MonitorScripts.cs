using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed record MonitorScriptOption(int Id, string Name, ActionScriptType Runtime);

internal static class MonitorScripts
{
    internal static IQueryable<ScriptAction> Available(CloneDeployDbContext db) =>
        db.ScriptActions.AsNoTracking().Where(s => s.IsMonitoring && !s.IsCondition && !s.AddInventoryCollection &&
            s.ManagedCredentialId == null && s.ActionReference!.ArchivedAtUtc == null && s.ScriptContents != null &&
            s.ScriptContents.Length > 0 && s.ScriptContents.Length <= MonitorScript.MaxLength &&
            !db.ActionFiles.Any(f => f.ActionGuid == s.Guid));

    internal static IQueryable<MonitorDefinition> ForPlatforms(this IQueryable<MonitorDefinition> query, PolicyPlatforms mask) =>
        query.Where(m => m.Type != MonitorType.Script ||
            (mask & PolicyPlatforms.Windows) != 0 && m.WindowsScriptId != null ||
            (mask & PolicyPlatforms.MacOS) != 0 && m.MacScriptId != null ||
            (mask & PolicyPlatforms.Linux) != 0 && m.LinuxScriptId != null);

    internal static int? IdFor(this MonitorDefinition m, string os) => os switch
    {
        AgentPlatform.Windows => m.WindowsScriptId,
        AgentPlatform.MacOS => m.MacScriptId,
        AgentPlatform.Linux => m.LinuxScriptId,
        _ => null
    };

    internal static PolicyPlatforms Platforms(this MonitorDefinition m) =>
        (m.WindowsScriptId != null ? PolicyPlatforms.Windows : PolicyPlatforms.None) |
        (m.MacScriptId != null ? PolicyPlatforms.MacOS : PolicyPlatforms.None) |
        (m.LinuxScriptId != null ? PolicyPlatforms.Linux : PolicyPlatforms.None);
}

public sealed partial class MonitoringAdministration
{
    private Task<bool> CanDeployAsync() => access.AllowedAsync(Constants.Permissions.ActionDeploy);

    public Task<ServiceResult<List<MonitorScriptOption>>> ScriptsAsync() => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync()) return ServiceResult<List<MonitorScriptOption>>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var scripts = MonitorScripts.Available(db);
        if (!await CanEditAsync() || !await CanDeployAsync())
            scripts = scripts.Where(s => db.Set<MonitorDefinition>().Any(m =>
                m.WindowsScriptId == s.Id || m.LinuxScriptId == s.Id || m.MacScriptId == s.Id));
        return ServiceResult<List<MonitorScriptOption>>.Ok(await scripts.OrderBy(s => s.Name)
            .Select(s => new MonitorScriptOption(s.Id, s.Name, s.ScriptType)).ToListAsync());
    }, logger);

    private async Task<ServiceResult> CheckScriptsAsync(CloneDeployDbContext db, MonitorDefinition m, ScriptCheckSettings settings)
    {
        if (!await CanDeployAsync()) return ServiceResult.Fail(Forbidden);
        if (m.SampleSeconds < 60 || settings.TimeoutSeconds > m.SampleSeconds) return ServiceResult.Fail("Monitoring.ScriptTiming");
        var ids = new[] { m.WindowsScriptId, m.MacScriptId, m.LinuxScriptId }.OfType<int>().Distinct().ToArray();
        if (ids.Length == 0) return ServiceResult.Fail("Monitoring.ScriptRequired");
        var scripts = await MonitorScripts.Available(db).Where(s => ids.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.ScriptType);
        foreach (var platform in PolicyPlatformRules.Choices)
            if (m.IdFor(PolicyPlatformRules.Name(platform)) is int id &&
                (!scripts.TryGetValue(id, out var runtime) || (PolicyPlatformRules.Script(runtime, false) & platform) == 0))
                return ServiceResult.Fail("Monitoring.ScriptRequired");
        return ServiceResult.Ok();
    }
}
