using System.Text.Json;
using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal static class LinuxUpdateStorage
{
    internal static bool Valid(LinuxUpdateReport report) =>
        report.CollectedAtUtc.Kind == DateTimeKind.Utc && report.CollectedAtUtc != default &&
        report.Manager is "apt" or "dnf" or "dnf5" or "unknown" &&
        report.Detail is { Length: <= 1000 } && (report.VerificationFailed
            ? report.Success && report.Pending is null && report.Installed is { Count: 0 } && report.Manager != "unknown"
            : !report.Success || report.Pending is not null) &&
        report.Pending is null or { Count: <= 20000 } && report.Installed is { Count: <= 20000 } &&
        report.Installed.Concat(report.Pending ?? []).All(x => x is not null && x.Name is { Length: > 0 and <= 256 }
            && x.Architecture is { Length: <= 64 } && x.Installed is { Length: <= 512 } && x.Available is { Length: <= 512 });

    // Both callers hold the same per-device transaction lock.
    internal static async Task<DeviceLinuxUpdates> GetAsync(CloneDeployDbContext db, int deviceId, CancellationToken ct)
    {
        var state = await db.LinuxUpdateStates.SingleOrDefaultAsync(x => x.DeviceId == deviceId, ct);
        if (state is not null) return state;
        state = new DeviceLinuxUpdates { DeviceId = deviceId };
        db.LinuxUpdateStates.Add(state);
        return state;
    }

    internal static DateTime ApplyScan(DeviceLinuxUpdates state, LinuxUpdateReport report, DateTime received)
    {
        var collected = report.CollectedAtUtc <= received ? report.CollectedAtUtc : received;
        // A delayed policy result can arrive after a newer full inventory.
        if (report.VerificationFailed || state.LastScanUtc > collected) return collected;
        state.Manager = report.Manager;
        state.RebootRequired = report.RebootRequired;
        if (report.Pending is { } pending)
        {
            state.PendingJson = JsonSerializer.Serialize(pending);
            state.Available = pending.Count;
            state.Security = pending.Any(x => x.Security is null) ? null : pending.Count(x => x.Security == true);
            state.LastScanUtc = collected;
        }
        return collected;
    }
}
