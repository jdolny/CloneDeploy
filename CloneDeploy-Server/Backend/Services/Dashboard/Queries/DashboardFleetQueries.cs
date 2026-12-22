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
        devices = devices.Where(d => d.AgentPlatform == AgentPlatform.Windows);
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
    // Use the same platform/architecture selection for the card and its filtered device list.
    // Before first inventory the Linux target is known only if both builds match.
    private sealed class FleetMember
    {
        public required Device Device { get; init; }
        public required string Platform { get; init; }
    }

    private static IQueryable<FleetMember> Members(IQueryable<Device> devices) => devices.Select(d => new FleetMember
    {
        Device = d,
        Platform = d.AgentPlatform != AgentPlatform.Linux ? d.AgentPlatform :
            d.Os != null && d.Os.NativeArchitecture == "arm64" ? "linux-arm64" :
            d.Os != null && d.Os.NativeArchitecture == "x64" ? "linux-x64" : AgentPlatform.Linux
    });

    private sealed record Targets(Version? Windows, Version? Mac, Version? Linux, Version? Arm64)
    {
        public Version? For(string platform) => platform switch
        {
            AgentPlatform.Windows => Windows,
            AgentPlatform.MacOS => Mac,
            "linux-x64" => Linux,
            "linux-arm64" => Arm64,
            AgentPlatform.Linux when Linux == Arm64 => Linux,
            _ => null
        };
    }

    internal static async Task<DashboardFleetDto> ReadAsync(CloneDeployDbContext db, DateTime asOf, string? preparedVersion,
        string? macVersion, string? linuxVersion = null, string? linuxArm64Version = null, bool showUpdates = true, bool showAgents = true)
    {
        var devices = Managed(db);
        var updates = new List<DashboardFleetCount>();
        if (showUpdates) foreach (var bucket in UpdateBuckets) updates.Add(new(bucket, await Updates(devices, bucket, asOf).CountAsync()));
        if (!showAgents)
            return new(0, null, updates, []) { WindowsDevices = await devices.CountAsync(d => d.AgentPlatform == AgentPlatform.Windows) };
        var versions = await Members(devices).GroupBy(d => new { d.Platform, d.Device.ClientVersion })
            .Select(g => new { g.Key.Platform, g.Key.ClientVersion, Count = g.Count() }).ToListAsync();
        var targets = new Targets(VersionOf(preparedVersion), VersionOf(macVersion), VersionOf(linuxVersion), VersionOf(linuxArm64Version));
        var agents = AgentBuckets.Select(bucket => new DashboardFleetCount(bucket,
            versions.Where(v => AgentBucket(v.ClientVersion, targets.For(v.Platform)) == bucket).Sum(v => v.Count))).ToList();
        return new(versions.Sum(v => v.Count), targets.Windows?.ToString(), updates, agents)
        {
            WindowsDevices = versions.Where(v => v.Platform == AgentPlatform.Windows).Sum(v => v.Count),
            MacPreparedVersion = targets.Mac?.ToString(),
            LinuxPreparedVersion = targets.Linux?.ToString(),
            LinuxArm64PreparedVersion = targets.Arm64?.ToString()
        };
    }

    internal static async Task<List<DashboardFleetDeviceDto>> DevicesAsync(CloneDeployDbContext db, string bucket, DateTime asOf,
        string? targetVersion, string? macVersion, string? linuxVersion = null, string? linuxArm64Version = null)
    {
        var devices = Managed(db);
        if (UpdateBuckets.Contains(bucket)) devices = Updates(devices, bucket, asOf);
        else
        {
            var targets = new Targets(VersionOf(targetVersion), VersionOf(macVersion), VersionOf(linuxVersion), VersionOf(linuxArm64Version));
            var members = Members(devices);
            var reported = await members.Select(m => new { m.Platform, m.Device.ClientVersion }).Distinct().ToListAsync();
            var matches = reported.Where(v => AgentBucket(v.ClientVersion, targets.For(v.Platform)) == bucket)
                .GroupBy(v => v.Platform).ToList();
            if (matches.Count == 0) return [];
            // Keep version parsing in memory on distinct versions, and filtering and paging in SQL.
            devices = matches.Select(group =>
            {
                var platform = group.Key;
                var versions = group.Select(v => v.ClientVersion).ToArray();
                return members.Where(m => m.Platform == platform && versions.Contains(m.Device.ClientVersion))
                    .Select(m => m.Device);
            }).Aggregate((a, b) => a.Concat(b));
        }
        return await devices.OrderBy(d => d.Name).ThenBy(d => d.Id).Take(200)
            .Select(d => new DashboardFleetDeviceDto(d.Id, d.Name, d.ClientVersion, d.LastCheckinAtUtc,
                d.WindowsUpdateScan == null ? null : (DateTime?)d.WindowsUpdateScan.CollectedAtUtc,
                d.WindowsUpdateScan == null ? null : d.WindowsUpdateScan.RebootRequired, d.AgentPlatform)).ToListAsync();
    }
}
