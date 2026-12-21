using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Server.Backend.Services;

public sealed record InternetDestination(string Host, NetworkOutcome Outcome, int Sent, int Received, double? Latency)
{
    public double? Loss => Sent == 0 ? null : 100d * (Sent - Received) / Sent;
}

internal sealed record InternetPoll(InternetDestination[] Results, int Minimum)
{
    public int Successful => Results.Count(r => r.Received > 0);
    public NetworkOutcome Outcome => Successful >= Minimum ? NetworkOutcome.Available :
        Successful + Results.Count(r => r.Outcome is NetworkOutcome.Unavailable or NetworkOutcome.Blocked) >= Minimum
            ? NetworkOutcome.Unavailable : NetworkOutcome.NoResponse;
    public double? Latency => Successful == 0 ? null :
        Results.Sum(r => r.Received * (r.Latency ?? 0)) / Results.Sum(r => r.Received);
    public double? Loss
    {
        get
        {
            var sent = Results.Sum(r => r.Sent);
            return sent == 0 ? null : 100d * (sent - Results.Sum(r => r.Received)) / sent;
        }
    }

    // Use the existing Ping protocol for both local and remote checks. One destination has
    // at most one request in flight. Four destinations fit the probe's four execution slots.
    internal static async Task<InternetPoll?> RunAsync(INetworkSource source, TimeProvider clock, int? probeId,
        Guid device, NetworkSettings settings, CancellationToken ct, string? singleHost = null)
    {
        var options = settings.Internet;
        if (settings.Validate() != null || options == null && singleHost == null) return null;
        async Task<InternetDestination> TestAsync(string host)
        {
            var sent = 0;
            var received = 0;
            var elapsed = 0d;
            var outcome = NetworkOutcome.Unavailable;
            for (var attempt = 0; attempt < InternetSettings.Attempts; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                var request = new NetworkRequest(Guid.NewGuid(), device, clock.GetUtcNow().AddSeconds(settings.TimeoutSeconds + 4),
                    host, MonitorType.Ping, new NetworkSettings { TimeoutSeconds = settings.TimeoutSeconds });
                var reply = await source.RunAsync(probeId, request, ct);
                outcome = reply != null && reply.Valid(request.Id) ? reply.Outcome : NetworkOutcome.Unavailable;
                if (outcome is not (NetworkOutcome.Available or NetworkOutcome.NoResponse)) break;
                sent++;
                if (outcome != NetworkOutcome.Available) continue;
                received++;
                elapsed += reply!.Milliseconds;
            }
            return new(host, received > 0 ? NetworkOutcome.Available : outcome, sent, received,
                received > 0 ? elapsed / received : null);
        }

        if (singleHost != null) return new([await TestAsync(singleHost)], 1);
        return new(await Task.WhenAll(options!.Destinations.Select(TestAsync)), options.MinimumSuccessful);
    }
}
