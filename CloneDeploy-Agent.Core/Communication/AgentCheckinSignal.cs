using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent;

/// <summary>
/// Wakes the normal check-in cycle for server commands and admitted self-service policies.
/// </summary>
public sealed class AgentCheckinSignal
{
    private const int MaximumRecentSignals = 128;

    private readonly SemaphoreSlim signal = new(0, 1);
    private readonly Queue<Guid> recent = new();
    private readonly object gate = new();
    private readonly TimeProvider clock;
    private long? lastSelfServiceRequest;

    public AgentCheckinSignal(TimeProvider? clock = null) => this.clock = clock ?? TimeProvider.System;

    public string RequestFromPolicy(AgentPolicyContent policy, bool selfService)
    {
        var settings = policy.Settings;
        if (!selfService || !settings.Flag("RequestAgentCheckIn") ||
            settings.Number("Trigger") != (int)PolicyTrigger.SelfServiceOnly ||
            settings.Number("ExecutionType", -1) != (int)PolicyExecutionType.Install)
            throw new InvalidDataException("Agent check-in requires an admitted self-service-only install policy.");

        lock (gate)
        {
            var now = clock.GetTimestamp();
            if (lastSelfServiceRequest is long previous && clock.GetElapsedTime(previous, now) < TimeSpan.FromMinutes(1))
                return "Agent check-in already requested within the last 60 seconds.";
            lastSelfServiceRequest = now;
            Wake();
            return "Agent check-in requested.";
        }
    }

    private void Wake()
    {
        // Both producers hold gate. A pending wake already covers this request.
        if (signal.CurrentCount == 0) signal.Release();
    }

    public AgentCheckinReceipt Receive(AgentCheckinCommand request, Guid deviceGuid)
    {
        if (request.RequestId == Guid.Empty || request.DeviceGuid != deviceGuid
            || request.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            return new(request.RequestId, false);

        lock (gate)
        {
            if (!recent.Contains(request.RequestId))
            {
                recent.Enqueue(request.RequestId);

                if (recent.Count > MaximumRecentSignals)
                    recent.Dequeue();

                Wake();
            }
        }

        return new(request.RequestId, true);
    }

    public Task WaitAsync(CancellationToken ct) => signal.WaitAsync(ct);
}
