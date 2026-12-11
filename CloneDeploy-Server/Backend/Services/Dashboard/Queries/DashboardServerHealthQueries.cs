using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal static class DashboardServerHealthQueries
{
    internal static Task<List<DashboardServerHealthDto>> ReadAsync(CloneDeployDbContext db, bool canViewUpdates) =>
        db.Devices.AsNoTracking()
            .Where(d => d.ArchivedAtUtc == null && d.ProvisionStatus == DeviceProvisionStatus.Provisioned &&
                d.AgentPlatform == AgentPlatform.Windows && d.Os != null && d.Os.Caption != null &&
                d.Os.Caption.ToLower().Contains("server"))
            .OrderBy(d => d.Name).ThenBy(d => d.Id)
            .Select(d => new DashboardServerHealthDto(d.Id, d.Name, d.LastCheckinAtUtc, d.LastInventoryAtUtc,
                d.WindowsUpdateScan == null ? null : (DateTime?)d.WindowsUpdateScan.CollectedAtUtc,
                d.WindowsUpdateScan != null && d.WindowsUpdateScan.Succeeded,
                d.WindowsUpdateScan == null ? null : d.WindowsUpdateScan.RebootRequired,
                canViewUpdates ? (int?)d.WindowsUpdates.Count(u => !u.IsInstalled && u.IsHidden != true &&
                    u.RevisionNumber >= 0 && u.WindowsUpdate != null &&
                    u.WindowsUpdate.ApprovedRevisionNumber == u.RevisionNumber &&
                    u.WindowsUpdate.RevisionNumber == u.RevisionNumber && u.WindowsUpdate.UpdateId != null) : null,
                d.LogicalVolumes.Count(v => v.SizeGB > 0),
                d.LogicalVolumes.Where(v => v.SizeGB > 0 && v.FreeSpacePercent < 10)
                    .OrderBy(v => v.Drive)
                    .Select(v => new DashboardServerVolumeDto(v.Drive, v.FreeSpaceGB, v.FreeSpacePercent)).ToList()))
            .ToListAsync();
}
