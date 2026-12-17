using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Linux;

internal sealed class LinuxPower
{
    private readonly Dictionary<Guid, (AgentDeviceOperation Operation, DateTimeOffset Expires)> scheduled = [];
    private DateTimeOffset pendingUntil;
    internal bool Pending => DateTimeOffset.UtcNow < pendingUntil;
    internal Func<string, CancellationToken, Task> Schedule { get; init; } = (operation, ct) =>
        LinuxTools.RunAsync("/usr/bin/systemd-run", ct, "--collect", "--unit=clonedeploy-agent-power",
            "--on-active=30s", "--timer-property=AccuracySec=1s", "/usr/bin/systemctl", operation);

    // Called under the device work gate so a power request cannot interrupt package installation.
    internal async Task<AgentDeviceToolReply> ExecuteAsync(AgentDeviceToolRequest request, Guid device, CancellationToken ct)
    {
        AgentDeviceToolReply Reply(bool ok, string message) => AgentDeviceToolReply.Result(request.RequestId, ok, message);
        var now = DateTimeOffset.UtcNow;
        if (device == Guid.Empty || request.DeviceGuid != device || request.RequestId == Guid.Empty ||
            request.ExpiresAtUtc <= now || request.ExpiresAtUtc > now.AddMinutes(2) ||
            request.Operation is not (AgentDeviceOperation.Reboot or AgentDeviceOperation.Shutdown))
            return Reply(false, "Unsupported or expired Linux power request.");
        foreach (var id in scheduled.Where(x => x.Value.Expires <= now).Select(x => x.Key).ToArray())
            scheduled.Remove(id);
        if (scheduled.TryGetValue(request.RequestId, out var previous))
            return Reply(previous.Operation == request.Operation, "This request was already scheduled.");
        if (Pending) return Reply(false, "A power action is already scheduled.");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            await Schedule(request.Operation == AgentDeviceOperation.Reboot ? "reboot" : "poweroff", timeout.Token);
            scheduled.Add(request.RequestId, (request.Operation, request.ExpiresAtUtc));
            pendingUntil = DateTimeOffset.UtcNow.AddMinutes(1);
            Console.WriteLine($"Scheduled {request.Operation} for request {request.RequestId}.");
            return Reply(true, "Power action scheduled in 30 seconds.");
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return Reply(false, "systemd could not schedule the power action."); }
    }
}
