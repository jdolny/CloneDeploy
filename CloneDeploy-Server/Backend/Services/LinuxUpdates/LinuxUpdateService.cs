using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed record LinuxUpdateRow(int Id, string Name, string? Distribution, int? Available, int? Security,
    bool? RebootRequired, DateTime? LastScanUtc, DateTime? LastInstallUtc, bool? Success);

public sealed class LinuxUpdateService(ICloneDeployDbFactory factory, AuthenticationStateProvider authentication,
    IAuthorizationService authorization)
{
    public async Task<List<LinuxUpdateRow>> FleetAsync()
    {
        if (await PolicyActionAccess.UserAsync(authentication, authorization, Constants.Permissions.ReportLinuxUpdates) is null)
            throw new UnauthorizedAccessException();
        await using var db = await factory.CreateContextAsync();
        return await (from device in db.Devices.AsNoTracking()
                      where device.AgentPlatform == AgentPlatform.Linux && device.ArchivedAtUtc == null
                      join status in db.LinuxUpdateStates on device.Id equals status.DeviceId into states
                      from state in states.DefaultIfEmpty()
                      orderby device.Name
                      select new LinuxUpdateRow(device.Id, device.Name, device.Os == null ? null : device.Os.Caption,
                          state.Available, state.Security, state.RebootRequired, state.LastScanUtc, state.LastInstallUtc,
                          state == null ? null : state.Success)).ToListAsync();
    }

    public async Task<DeviceLinuxUpdates?> DeviceAsync(int deviceId)
    {
        if (await PolicyActionAccess.UserAsync(authentication, authorization, Constants.Permissions.DeviceView) is null &&
            await PolicyActionAccess.UserAsync(authentication, authorization, Constants.Permissions.ReportLinuxUpdates) is null)
            throw new UnauthorizedAccessException();
        await using var db = await factory.CreateContextAsync();
        return await db.LinuxUpdateStates.AsNoTracking().SingleOrDefaultAsync(s => s.DeviceId == deviceId &&
            s.Device.AgentPlatform == AgentPlatform.Linux && s.Device.ArchivedAtUtc == null);
    }
}
