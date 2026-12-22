using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

// One instance per monitor revision. Call with monotonic time and consecutive samples.
// A collector that misses a sample calls Unavailable so the gap cannot count toward a duration.
public sealed class MonitorEvaluator(MonitorSettings settings, MonitorSeverity? active = null)
{
    private TimeSpan? _warningSince, _criticalSince, _healthySince;
    public MonitorSeverity? Active { get; private set; } = active;

    public void Unavailable() => _warningSince = _criticalSince = _healthySince = null;

    public MonitorTransition? Usage(double percent, TimeSpan now)
    {
        if (settings is not PerformanceSettings usage) throw new InvalidOperationException();
        if (!usage.ValidSample(percent))
        {
            Unavailable();
            return null;
        }
        var (warning, critical, recovery) = usage.Thresholds();
        return Evaluate(percent >= warning, percent >= critical,
            percent <= recovery, usage.DurationSeconds, usage.RecoverySeconds, now);
    }

    public MonitorTransition? Condition(bool triggered, TimeSpan now)
    {
        if (settings is not ConditionSettings check) throw new InvalidOperationException();
        return Evaluate(triggered && check.Severity == MonitorSeverity.Warning,
            triggered && check.Severity == MonitorSeverity.Critical, !triggered,
            check.DurationSeconds, check.RecoverySeconds, now);
    }

    public MonitorTransition? Occurrences(int countInWindow, TimeSpan now)
    {
        if (settings is not OccurrenceSettings check) throw new InvalidOperationException();
        ArgumentOutOfRangeException.ThrowIfNegative(countInWindow);
        return Condition(countInWindow >= check.Count, now);
    }

    private MonitorTransition? Evaluate(bool warning, bool critical, bool recovered, int duration, int recovery, TimeSpan now)
    {
        bool Sustained(ref TimeSpan? start, bool matches, int seconds)
        {
            if (!matches) { start = null; return false; }
            start ??= now;
            return now - start.Value >= TimeSpan.FromSeconds(seconds);
        }

        // Track these independently so a brief critical spike doesn't reset a sustained warning.
        var warn = Sustained(ref _warningSince, warning, duration);
        var escalate = Sustained(ref _criticalSince, critical, duration);
        var clear = Sustained(ref _healthySince, recovered, recovery);
        var previous = Active;
        if (clear) Active = null;
        else if (escalate) Active = MonitorSeverity.Critical;
        else if (warn && Active == null) Active = MonitorSeverity.Warning;
        return previous == Active ? null : new(previous, Active);
    }
}
