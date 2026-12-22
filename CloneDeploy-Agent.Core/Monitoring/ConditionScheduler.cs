using System.Diagnostics;
using System.Net.Http.Json;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

internal sealed class ConditionState(AgentMonitor rule, MonitorSettings settings)
{
    private MonitorSeverity? current = rule.Active;
    private TimeSpan? since;
    private int count;
    private string? lastHash;

    public void Interrupt()
    {
        count = 0;
        since = null;
    }

    public MonitoringReport? Observe(CheckResult result, TimeSpan now, DateTime utc)
    {
        var level = result.Level;
        var hashChange = level != null && result.FileHash != null && result.FileHash != lastHash;
        if (level == current && !hashChange || level != null && level < current)
        {
            count = 0;
            since = null;
            return null;
        }

        since ??= now;
        count++;
        if (settings is ScriptCheckSettings script)
        {
            if (count < (level == null ? script.Successes : script.Failures)) return null;
        }
        else if (settings is ConditionSettings condition &&
                 (now - since.Value).TotalSeconds < (level == null ? condition.RecoverySeconds : condition.DurationSeconds))
            return null;

        count = 0;
        since = null;
        var change = new MonitorTransition(current, level);
        current = level;
        lastHash = result.FileHash;
        var detail = result.Detail == null ? null : new string(result.Detail.Take(512)
            .Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        return new(Guid.NewGuid(), rule.Id, rule.Revision, utc, 1, 0, 0, 0, change)
            { Detail = detail, FileHash = result.FileHash };
    }
}

// One loop per assigned check. Repeated check-ins preserve the timers and consecutive sample counts.
internal sealed class ConditionScheduler(string directory, Func<Guid, HttpClient> client, Action<Guid, MonitoringReport> emit, Action<string> log)
{
    private sealed record Loop(Guid Owner, AgentMonitor Rule, CancellationTokenSource Stop, Task Work);
    private readonly Dictionary<int, Loop> loops = [];
    private readonly List<Task> retiring = [];
    private readonly SemaphoreSlim downloads = new(2);
    private readonly ConditionChecks checks = new(directory);

    internal void Configure(Guid owner, MonitoringConfiguration config)
    {
        retiring.RemoveAll(t => t.IsCompleted);
        var keep = new HashSet<int>();
        foreach (var rule in config.Monitors)
        {
            if (!Enum.IsDefined(rule.Type) || !MonitorCatalog.Get(rule.Type).AgentCheck ||
                MonitorCatalog.Get(rule.Type).SupportsHistory || rule.SampleSeconds is < 10 or > 3600 ||
                rule.Type == MonitorType.Script && rule.SampleSeconds < 60) continue;
            MonitorSettings settings;
            try { settings = rule.ReadSettings(); }
            catch (System.Text.Json.JsonException) { continue; }
            if (settings.Validate() != null || !keep.Add(rule.Id)) continue;
            if (loops.TryGetValue(rule.Id, out var old))
            {
                if (!old.Work.IsCompleted && old.Owner == owner && old.Rule.Revision == rule.Revision &&
                    old.Rule.AcceptedHash == rule.AcceptedHash && old.Rule.Script == rule.Script) continue;
                Retire(old);
            }
            var stop = new CancellationTokenSource();
            var token = stop.Token;
            loops[rule.Id] = new(owner, rule, stop, Task.Run(async () =>
            {
                if (old != null) await old.Work;
                await RunAsync(owner, rule, settings, token);
            }));
        }
        foreach (var loop in loops.Values.Where(l => !keep.Contains(l.Rule.Id)).ToArray()) Retire(loop);
    }

    private void Retire(Loop loop)
    {
        loops.Remove(loop.Rule.Id);
        loop.Stop.Cancel();
        retiring.Add(loop.Work.ContinueWith(_ => loop.Stop.Dispose(), TaskScheduler.Default));
    }

    private async Task RunAsync(Guid owner, AgentMonitor rule, MonitorSettings settings, CancellationToken ct)
    {
        try
        {
            await Task.Delay(Random.Shared.Next(5000), ct);
            var state = new ConditionState(rule, settings);
            var category = MonitorCatalog.Get(rule.Type).Category;
            using var logs = category == MonitorCategory.Logs || settings is IDetection
                ? new LogChecks(directory, owner, rule, (OccurrenceSettings)settings, TimeProvider.System) : null;
            var unavailable = false;
            var watch = Stopwatch.StartNew();
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(rule.SampleSeconds));
            do
            {
                CheckResult result;
                try
                {
                    if (rule.Type == MonitorType.Script && rule.Script == null)
                    {
                        await downloads.WaitAsync(ct);
                        try
                        {
                            using var http = client(owner);
                            http.Timeout = TimeSpan.FromSeconds(30);
                            var script = await http.GetFromJsonAsync<MonitorScript>(
                                $"api/agent/v1/monitoring/scripts/{rule.Id}/{rule.Revision:D}", ct);
                            rule = rule with { Script = script ?? throw new InvalidDataException() };
                        }
                        finally { downloads.Release(); }
                    }
                    result = await checks.ReadAsync(owner, rule, settings, ct, logs);
                    unavailable = false;
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    if (category is MonitorCategory.Security or MonitorCategory.Logs)
                    {
                        // Missing data interrupts the timer and preserves any open alert.
                        state.Interrupt();
                        if (!unavailable) log($"{category} monitor {rule.Id} ({rule.Type}) unavailable ({ex.GetType().Name}).");
                        unavailable = true;
                        continue;
                    }
                    var severity = settings is ScriptCheckSettings script ? script.ErrorSeverity : ((ConditionSettings)settings).Severity;
                    result = new(severity, ex is OperationCanceledException ? "Check timed out" : $"Check failed ({ex.GetType().Name})");
                }
                ct.ThrowIfCancellationRequested();
                if (state.Observe(result, watch.Elapsed, DateTime.UtcNow) is { } report) emit(owner, report);
            } while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) { log($"Monitor {rule.Id} stopped ({ex.GetType().Name})."); }
    }

    public Task StopAsync()
    {
        foreach (var loop in loops.Values.ToArray()) Retire(loop);
        return Task.WhenAll(retiring);
    }
}
