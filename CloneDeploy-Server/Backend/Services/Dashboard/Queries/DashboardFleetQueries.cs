using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal static class DashboardFleetQueries
{
    internal static readonly string[] UpdateBuckets = ["updates-missing", "updates-servers-missing", "updates-restart", "updates-stale"];
    internal static readonly string[] AgentBuckets = ["agent-current", "agent-older", "agent-newer", "agent-unknown"];
    private static IQueryable<Device> Managed(CloneDeployDbContext db) => db.Devices.AsNoTracking()
        .Where(d => d.ArchivedAtUtc == null && d.ProvisionStatus == DeviceProvisionStatus.Provisioned);

    internal static Version? VersionOf(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return AgentUpdateOffer.ParseVersion(value); }
        catch (InvalidDataException) { return null; }
    }
    private static string AgentBucket(string? value, Version? target)
    {
        var version = VersionOf(value);
        return version is null || target is null ? "agent-unknown" : version < target ? "agent-older" : version > target ? "agent-newer" : "agent-current";
    }
    private static IQueryable<Device> Updates(IQueryable<Device> devices, string bucket, DateTime asOf)
    {
        var cutoff = asOf.AddDays(-7);
        return bucket switch
        {
            "updates-missing" => devices.Where(d => d.WindowsUpdates.Any(u => !u.IsInstalled && u.IsHidden != true &&
                u.RevisionNumber >= 0 && u.WindowsUpdate!.ApprovedRevisionNumber == u.RevisionNumber &&
                u.WindowsUpdate.RevisionNumber == u.RevisionNumber && u.WindowsUpdate.UpdateId != null)),
            "updates-servers-missing" => Updates(devices.Where(d => d.AgentPlatform == AgentPlatform.Windows &&
                d.Os != null && d.Os.Caption != null && d.Os.Caption.ToLower().Contains("server")), "updates-missing", asOf),
            "updates-restart" => devices.Where(d => d.WindowsUpdateScan != null && d.WindowsUpdateScan.RebootRequired == true),
            "updates-stale" => devices.Where(d => d.WindowsUpdateScan == null || !d.WindowsUpdateScan.Succeeded ||
                d.WindowsUpdateScan.CollectedAtUtc < cutoff),
            _ => throw new ArgumentException("Invalid update bucket.")
        };
    }
    internal static async Task<DashboardFleetDto> ReadAsync(CloneDeployDbContext db, DateTime asOf, string? preparedVersion, string? macVersion)
    {
        var devices = Managed(db);
        var updates = new List<DashboardFleetCount>();
        foreach (var bucket in UpdateBuckets) updates.Add(new(bucket, await Updates(devices, bucket, asOf).CountAsync()));
        var versions = await devices.GroupBy(d => new { d.AgentPlatform, d.ClientVersion }).Select(g => new { Platform = g.Key.AgentPlatform, Version = g.Key.ClientVersion, Count = g.Count() }).ToListAsync();
        var target = VersionOf(preparedVersion);
        var macTarget = VersionOf(macVersion);
        var agents = AgentBuckets.Select(bucket => new DashboardFleetCount(bucket,
            versions.Where(v => AgentBucket(v.Version, v.Platform == AgentPlatform.Windows ? target : v.Platform == AgentPlatform.MacOS ? macTarget : null) == bucket).Sum(v => v.Count))).ToList();
        return new(versions.Sum(v => v.Count), target?.ToString(), updates, agents) { MacPreparedVersion = macTarget?.ToString() };
    }
    internal static async Task<List<DashboardFleetDeviceDto>> DevicesAsync(CloneDeployDbContext db, string bucket, DateTime asOf, string? targetVersion, string? macVersion)
    {
        var devices = Managed(db);
        if (UpdateBuckets.Contains(bucket)) devices = Updates(devices, bucket, asOf);
        else
        {
            var target = VersionOf(targetVersion);
            var macTarget = VersionOf(macVersion);
            var reported = await devices.Select(d => new { d.AgentPlatform, d.ClientVersion }).Distinct().ToListAsync();
            var windows = reported.Where(v => v.AgentPlatform == AgentPlatform.Windows && AgentBucket(v.ClientVersion, target) == bucket).Select(v => v.ClientVersion).ToArray();
            var mac = reported.Where(v => v.AgentPlatform == AgentPlatform.MacOS && AgentBucket(v.ClientVersion, macTarget) == bucket).Select(v => v.ClientVersion).ToArray();
            devices = devices.Where(d =>
                (d.AgentPlatform == AgentPlatform.Windows && windows.Contains(d.ClientVersion)) ||
                (d.AgentPlatform == AgentPlatform.MacOS && mac.Contains(d.ClientVersion)) ||
                (bucket == "agent-unknown" && d.AgentPlatform != AgentPlatform.Windows && d.AgentPlatform != AgentPlatform.MacOS));
        }
        return await devices.OrderBy(d => d.Name).ThenBy(d => d.Id).Take(200)
            .Select(d => new DashboardFleetDeviceDto(d.Id, d.Name, d.ClientVersion, d.LastCheckinAtUtc,
                d.WindowsUpdateScan == null ? null : (DateTime?)d.WindowsUpdateScan.CollectedAtUtc,
                d.WindowsUpdateScan == null ? null : d.WindowsUpdateScan.RebootRequired)).ToListAsync();
    }
}
