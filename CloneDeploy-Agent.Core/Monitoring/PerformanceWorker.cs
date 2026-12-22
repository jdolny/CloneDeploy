using System.Diagnostics;
using System.Net.Http.Json;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

public sealed class PerformanceWorker(Func<Guid, HttpClient> createClient, Action<string> log, string? directory = null) : IAsyncDisposable
{
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim changed = new(0, 1), ready = new(0, 1);
    private readonly Stopwatch elapsed = Stopwatch.StartNew();
    private readonly List<MonitoringReport> queue = [];
    private const int QueueLimit = 512;
    private Guid device;
    private MonitoringConfiguration? pending;
    private Task? work;
    private ConditionScheduler? checks;
    private HashSet<(int Id, Guid Revision)> assigned = [];

    private void Enqueue(Guid owner, MonitoringReport report)
    {
        lock (queue)
        {
            if (owner != device || !assigned.Contains((report.MonitorId, report.Revision))) return;
            if (queue.Count >= QueueLimit)
            {
                var index = queue.FindIndex(r => r.Transition == null);
                if (index < 0 && report.Transition == null) return;
                queue.RemoveAt(Math.Max(index, 0));
            }
            queue.Add(report);
            if (ready.CurrentCount == 0) ready.Release();
        }
    }

    public void Configure(Guid id, MonitoringConfiguration? config)
    {
        lock (queue)
        {
            if (config == null && device == id) return; // Transient configuration failure.
            if (device != id) queue.Clear();
            device = id;
            pending = config ?? new([]);
            assigned = pending.Monitors.Select(m => (m.Id, m.Revision)).ToHashSet();
            queue.RemoveAll(r => !assigned.Contains((r.MonitorId, r.Revision)));
            if (directory != null)
            {
                checks ??= new(directory, createClient, Enqueue, log);
                checks.Configure(id, pending);
            }
            if (work == null)
            {
                if (pending.Monitors.Count == 0) return;
                work = Task.WhenAll(Task.Run(SampleAsync), Task.Run(SendAsync));
            }
            if (changed.CurrentCount == 0) changed.Release();
        }
    }

    private async Task SampleAsync()
    {
        var engine = new PerformanceEngine(PerformanceSource.Read, log);
        var owner = Guid.Empty;
        while (!stop.IsCancellationRequested)
        {
            lock (queue)
            {
                if (pending != null)
                {
                    if (device != owner) engine.Configure(new([]), elapsed.Elapsed);
                    owner = device;
                    // Offset the first collection to spread reports after mass restarts.
                    engine.Configure(pending, elapsed.Elapsed + TimeSpan.FromSeconds(Random.Shared.NextDouble() * 5));
                    pending = null;
                }
            }
            var reports = new List<MonitoringReport>();
            var now = elapsed.Elapsed;
            var delay = engine.Tick(now, DateTime.UtcNow, reports.Add);
            foreach (var report in reports) Enqueue(owner, report);
            if (delay != Timeout.InfiniteTimeSpan)
                delay = TimeSpan.FromMilliseconds(Math.Max(1, (delay - (elapsed.Elapsed - now)).TotalMilliseconds));
            await changed.WaitAsync(delay, stop.Token);
        }
    }

    private async Task SendAsync()
    {
        var retry = 10;
        while (!stop.IsCancellationRequested)
        {
            await ready.WaitAsync(stop.Token);
            while (!stop.IsCancellationRequested)
            {
                MonitoringReport[] batch;
                Guid owner;
                lock (queue)
                {
                    if (queue.Count == 0) break;
                    batch = queue.OrderBy(r => r.Transition == null).Take(16).ToArray();
                    owner = device;
                }
                try
                {
                    using var client = createClient(owner);
                    using var response = await client.PostAsJsonAsync("api/agent/v1/monitoring/reports", batch, stop.Token);
                    response.EnsureSuccessStatusCode();
                    var sent = batch.Select(r => r.Id).ToHashSet();
                    lock (queue) queue.RemoveAll(r => sent.Contains(r.Id));
                    retry = 10;
                }
                catch (Exception ex) when (!stop.IsCancellationRequested)
                {
                    if (retry == 10) log($"Monitoring report deferred ({ex.GetType().Name}).");
                    await Task.Delay(TimeSpan.FromSeconds(retry + Random.Shared.Next(10)), stop.Token);
                    retry = Math.Min(300, retry * 2);
                }
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        if (checks != null) await checks.StopAsync();
        try { if (work != null) await work; }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        changed.Dispose();
        ready.Dispose();
        stop.Dispose();
    }
}
