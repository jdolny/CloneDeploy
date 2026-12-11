using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed class RebootCoordinationRuntime(ICloneDeployDbFactory factory, TimeProvider clock)
{
    // Share the same transaction lock with membership edits and deletion. PostgreSQL owns
    // this lock, so it also serializes requests arriving at different server instances.
    internal static Task LockAsync(CloneDeployDbContext db, CancellationToken ct = default) =>
        db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1920295535, 1)", ct);

    internal static bool TimedOut(RebootCoordinationGroup g, DateTime now) =>
        g.ReservationId != null && (g.NeedsReview || g.ReservedAtUtc is null ||
            now >= g.ReservedAtUtc.Value.AddMinutes(g.RecoveryTimeoutMinutes));

    internal static void Clear(RebootCoordinationGroup g)
    {
        g.ReservationId = null; g.RebootingDeviceId = null; g.RebootingDeviceName = null;
        g.ReservedBootId = null; g.ReservedAtUtc = null; g.RecoveryStartedAtUtc = null; g.NeedsReview = false;
        g.Revision = Guid.NewGuid();
    }

    public async Task<AgentRebootDecision> ProcessAsync(int deviceId, AgentRebootRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.BootId) || request.BootId.Length > 128 ||
            request.Operation is not ("heartbeat" or "reboot" or "imaging" or "shutdown" or "image-prep"))
            return new(false, true, "Restart deferred: invalid coordination request.");
        await using var db = await factory.CreateContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(db, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var device = await db.Devices.SingleOrDefaultAsync(d => d.Id == deviceId, ct);
        if (device is null || device.ArchivedAtUtc != null || device.ProvisionStatus != DeviceProvisionStatus.Provisioned ||
            device.AgentPlatform != AgentPlatform.Windows)
            return new(false, true, "Restart deferred: device is unavailable.");
        var state = await db.Set<RebootCoordinationAgentState>().SingleOrDefaultAsync(x => x.DeviceId == deviceId, ct);
        var previousSeen = state?.SeenAtUtc;
        var previousBoot = state?.BootId;
        if (state is null) { state = new() { DeviceId = deviceId }; db.Add(state); }
        state.SeenAtUtc = now; state.BootId = request.BootId;
        var group = await db.Set<RebootCoordinationGroup>().Include(x => x.Members)
            .SingleOrDefaultAsync(g => g.Members.Any(m => m.DeviceId == deviceId), ct);
        AgentRebootDecision answer;
        if (group is null) answer = new(true, false, "Device is not in a reboot coordination group.");
        else
        {
            if (TimedOut(group, now)) group.NeedsReview = true;
            if (request.Operation == "heartbeat" && group.RebootingDeviceId == deviceId &&
                group.ReservationId != null && !group.NeedsReview)
            {
                if (request.BootId == group.ReservedBootId) group.RecoveryStartedAtUtc = null;
                else
                {
                    if (previousBoot != request.BootId || previousSeen is null || previousSeen < now.AddSeconds(-90))
                        group.RecoveryStartedAtUtc = now;
                    group.RecoveryStartedAtUtc ??= now;
                    if (now >= group.RecoveryStartedAtUtc.Value.AddMinutes(group.StabilizationMinutes)) Clear(group);
                }
            }
            if (request.Operation == "heartbeat") answer = new(false, true, "Coordination status recorded.");
            else if (request.Operation is "shutdown" or "image-prep")
                answer = new(false, true, "Operation deferred: grouped servers cannot be shut down or image-prepared. Review group membership first.");
            else if (group.ReservationId != null)
                answer = new(false, true, group.NeedsReview ? "Restart deferred: the coordination group requires recovery review."
                    : $"Restart deferred: {group.RebootingDeviceName} is rebooting or stabilizing.");
            else
            {
                var peers = group.Members.Where(x => x.DeviceId != deviceId).Select(x => x.DeviceId).ToArray();
                var required = group.RequireAllOtherMembers ? peers.Length : group.MinimumAvailablePeers;
                var cutoff = now.AddMinutes(-group.CheckinFreshnessMinutes);
                // A fresh heartbeat proves coordination support as well as agent availability.
                var available = await db.Set<RebootCoordinationAgentState>().CountAsync(s => peers.Contains(s.DeviceId) &&
                    s.SeenAtUtc >= cutoff && s.Device.ArchivedAtUtc == null &&
                    s.Device.ProvisionStatus == DeviceProvisionStatus.Provisioned &&
                    s.Device.AgentPlatform == AgentPlatform.Windows &&
                    s.Device.LastCheckinAtUtc >= cutoff, ct);
                if (peers.Length == 0 || required < 1 || required > peers.Length || available < required)
                    answer = new(false, true, $"Restart deferred: {available} other servers available; {Math.Max(1, required)} required.");
                else
                {
                    group.ReservationId = Guid.NewGuid(); group.RebootingDeviceId = deviceId;
                    group.RebootingDeviceName = device.Name; group.ReservedBootId = request.BootId;
                    group.ReservedAtUtc = now; group.RecoveryStartedAtUtc = null; group.NeedsReview = false;
                    group.Revision = Guid.NewGuid();
                    answer = new(true, true, "Coordinated reboot reserved.", group.ReservationId);
                }
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return answer;
    }
}
