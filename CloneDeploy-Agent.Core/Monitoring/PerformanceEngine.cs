using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

// Only the sampler touches these accumulators. Check-ins preserve timers for unchanged rules.
internal sealed class PerformanceEngine(Func<MonitorType, PerformanceSample> read, Action<string> log)
{
    private sealed class Rule(AgentMonitor monitor, PerformanceSettings settings, TimeSpan start)
    {
        public readonly AgentMonitor Monitor = monitor;
        private readonly MonitorEvaluator evaluator = new(settings, monitor.Active);
        public TimeSpan Due = start;
        private TimeSpan last, period = start;
        private PerformanceSample? previous;
        private double sum, min = double.PositiveInfinity, max;
        private int count;

        public void Sample(PerformanceSample? sample, TimeSpan now, DateTime utc, Action<MonitoringReport> emit)
        {
            var interval = TimeSpan.FromSeconds(Monitor.SampleSeconds);
            Due = now + interval;
            var elapsed = now - last;
            if (elapsed > interval * 2)
            {
                previous = null;
                evaluator.Unavailable();
            }
            var value = settings is LoadAverageSettings load
                ? sample?.Load?.Measure(load)
                : sample?.PercentSince(previous, elapsed);
            previous = sample;
            last = now;
            if (value is double usage && settings.ValidSample(usage))
            {
                if (evaluator.Usage(usage, now) is { } transition)
                    emit(new(Guid.NewGuid(), Monitor.Id, Monitor.Revision, utc, 1, usage, usage, usage, transition));
                if (Monitor.ReportSeconds > 0)
                {
                    count++;
                    min = Math.Min(min, usage);
                    max = Math.Max(max, usage);
                    sum += usage;
                }
            }
            else evaluator.Unavailable();

            if (Monitor.ReportSeconds == 0 || now - period < TimeSpan.FromSeconds(Monitor.ReportSeconds)) return;
            if (count != 0)
                emit(new(Guid.NewGuid(), Monitor.Id, Monitor.Revision, utc, count, min, Math.Clamp(sum / count, min, max), max, null));
            period = now;
            count = 0;
            min = double.PositiveInfinity;
            max = sum = 0;
        }
    }

    private Dictionary<int, Rule> rules = [];
    private readonly HashSet<MonitorType> failed = [];

    internal void Configure(MonitoringConfiguration config, TimeSpan start)
    {
        var next = new Dictionary<int, Rule>();
        foreach (var monitor in config.Monitors)
        {
            if (monitor.SampleSeconds is < 10 or > 3600 || monitor.ReportSeconds is < 0 or > 86400 ||
                monitor.ReportSeconds != 0 && monitor.ReportSeconds < monitor.SampleSeconds ||
                !Enum.IsDefined(monitor.Type) || MonitorCatalog.Get(monitor.Type).Category != MonitorCategory.Performance) continue;
            if (rules.TryGetValue(monitor.Id, out var existing) && existing.Monitor.Revision == monitor.Revision)
                next[monitor.Id] = existing;
            else
            {
                try
                {
                    if (monitor.ReadSettings() is PerformanceSettings settings && settings.Validate() == null)
                        next[monitor.Id] = new Rule(monitor, settings, start);
                }
                catch (System.Text.Json.JsonException) { log($"Invalid settings for monitor {monitor.Id}."); }
            }
        }
        rules = next;
    }

    public bool Assigned(MonitoringReport report) => rules.TryGetValue(report.MonitorId, out var rule) &&
        rule.Monitor.Revision == report.Revision;

    public TimeSpan Tick(TimeSpan now, DateTime utc, Action<MonitoringReport> emit)
    {
        if (rules.Count == 0) return Timeout.InfiniteTimeSpan;
        foreach (var group in rules.Values.Where(r => r.Due <= now).GroupBy(r => r.Monitor.Type))
        {
            PerformanceSample? sample = null;
            try
            {
                sample = read(group.Key);
                if (sample.Links is { Count: 0 }) throw new InvalidDataException("No usable link speed.");
                failed.Remove(group.Key);
            }
            catch (Exception ex)
            {
                if (failed.Add(group.Key)) log($"Monitor {group.Key} unavailable ({ex.GetType().Name}).");
            }
            foreach (var rule in group) rule.Sample(sample, now, utc, emit);
        }
        return rules.Values.Min(r => r.Due) - now;
    }
}
