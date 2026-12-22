using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

// Scoped to one authenticated connection. No timer or background work on the endpoint.
internal sealed class LivePerformance(Guid device, TimeProvider clock, Func<MonitorType, PerformanceSample> read)
{
    public LivePerformance(Guid device) : this(device, TimeProvider.System, PerformanceSource.Read) { }

    private readonly object gate = new();
    private long last;
    private LivePerformanceReply? cached;
    private PerformanceSample? cpu, network;

    public LivePerformanceReply Capture(LivePerformanceRequest request)
    {
        lock (gate)
        {
            var utc = clock.GetUtcNow();
            if (device == Guid.Empty || request.DeviceGuid != device || request.RequestId == Guid.Empty ||
                request.ExpiresAtUtc <= utc || request.ExpiresAtUtc > utc.AddMinutes(1))
                return new(Guid.Empty, null, null, null, null);
            var stamp = clock.GetTimestamp();
            var elapsed = clock.GetElapsedTime(last, stamp);
            if (cached != null && elapsed < TimeSpan.FromSeconds(1))
                return cached with { RequestId = request.RequestId };
            if (elapsed > TimeSpan.FromSeconds(10)) cpu = network = null;
            last = stamp;
            var nextCpu = Read(MonitorType.CpuUsage);
            var nextNetwork = Read(MonitorType.NetworkUsage);
            cached = new(request.RequestId, nextCpu?.PercentSince(cpu, elapsed), Read(MonitorType.MemoryUsage)?.Value,
                Read(MonitorType.DiskUsage)?.Value, nextNetwork?.PercentSince(network, elapsed));
            cpu = nextCpu;
            network = nextNetwork;
            return cached;
        }
    }

    private PerformanceSample? Read(MonitorType type)
    {
        try { return read(type); }
        catch (Exception) { return null; } // Report unavailable counters individually.
    }
}
