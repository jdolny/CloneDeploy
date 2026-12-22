using System.Text.RegularExpressions;

namespace CloneDeploy_Agent.Contracts;

public abstract class MonitorSettings
{
    public abstract string? Validate();
    protected static bool Text(string? value, int max) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= max && !value.Any(char.IsControl);
}

public sealed record MonitorScript(ActionScriptType Runtime, string Contents, string? Arguments, string? WorkingDirectory)
{
    public const int MaxLength = 32768;
}

public sealed class ScriptCheckSettings : MonitorSettings
{
    public int TimeoutSeconds { get; set; } = 60;
    public int Failures { get; set; } = 2;
    public int Successes { get; set; } = 2;
    public MonitorSeverity ErrorSeverity { get; set; } = MonitorSeverity.Warning;
    public override string? Validate() => TimeoutSeconds is < 1 or > 300 || Failures is < 1 or > 100 ||
        Successes is < 1 or > 100 || !Enum.IsDefined(ErrorSeverity) ? "Monitoring.Invalid" : null;
}

public abstract class PerformanceSettings : MonitorSettings
{
    public int DurationSeconds { get; set; } = 300;
    public int RecoverySeconds { get; set; } = 120;
    public abstract (double Warning, double Critical, double Recovery) Thresholds();
    public bool ValidSample(double value) => double.IsFinite(value) && value >= 0 &&
        (this is LoadAverageSettings || value <= 100);
    public string Unit() => this is LoadAverageSettings { Normalize: false } ? "" : "%";

    public override string? Validate() =>
        DurationSeconds is < 0 or > 86400 || RecoverySeconds is < 0 or > 86400 ? "Monitoring.Timing" : null;
}

public sealed class LoadAverageSettings : PerformanceSettings
{
    public int Minutes { get; set; } = 5;
    public bool Normalize { get; set; } = true;
    public double Warning { get; set; } = 100;
    public double Critical { get; set; } = 150;
    public double Recovery { get; set; } = 80;

    public override (double Warning, double Critical, double Recovery) Thresholds() => (Warning, Critical, Recovery);

    public override string? Validate()
    {
        if (Minutes is not (1 or 5 or 15)) return "Monitoring.Invalid";
        if (!ValidSample(Recovery) || !(Recovery < Warning && Warning < Critical) || !ValidSample(Critical))
            return "Monitoring.LoadThresholds";
        return base.Validate();
    }
}

public sealed class UsageSettings : PerformanceSettings
{
    public int WarningPercent { get; set; } = 85;
    public int CriticalPercent { get; set; } = 95;
    public int RecoveryPercent { get; set; } = 75;
    public override (double Warning, double Critical, double Recovery) Thresholds() =>
        (WarningPercent, CriticalPercent, RecoveryPercent);

    public override string? Validate()
    {
        if (RecoveryPercent < 0 || RecoveryPercent >= WarningPercent ||
            WarningPercent >= CriticalPercent || CriticalPercent > 100) return "Monitoring.Thresholds";
        return base.Validate();
    }
}

public class ConditionSettings : MonitorSettings
{
    public MonitorSeverity Severity { get; set; } = MonitorSeverity.Warning;
    public int DurationSeconds { get; set; }
    public int RecoverySeconds { get; set; }

    public override string? Validate() => !Enum.IsDefined(Severity) || DurationSeconds is < 0 or > 86400 ||
        RecoverySeconds is < 0 or > 86400 ? "Monitoring.Invalid" : null;
}

public sealed class NamedCheckSettings : ConditionSettings
{
    public string Name { get; set; } = "";
    public override string? Validate() => Text(Name, 256) ? base.Validate() : "Monitoring.Invalid";
}

public sealed class FileCheckSettings : ConditionSettings
{
    public string Path { get; set; } = "";
    public override string? Validate() => Text(Path, 1024) ? base.Validate() : "Monitoring.Invalid";
}

public sealed class GroupChangeSettings : ConditionSettings
{
    public string Group { get; set; } = "";
    public bool Added { get; set; } = true;
    public bool Removed { get; set; } = true;
    public override string? Validate() => !Text(Group, 256) || Group is "." or ".." || Group.IndexOfAny(['/', '\\', ':']) >= 0 ||
        !(Added || Removed) ? "Monitoring.InvalidGroup" : base.Validate();
}

public class OccurrenceSettings : ConditionSettings
{
    public int Count { get; set; } = 10;
    public int WindowMinutes { get; set; } = 5;
    public override string? Validate() => Count is < 1 or > 1000000 || WindowMinutes is < 1 or > 1440
        ? "Monitoring.Invalid" : base.Validate();
}

public sealed class EventCheckSettings : OccurrenceSettings
{
    public string Channel { get; set; } = "System";
    public int EventId { get; set; }
    public override string? Validate() => !Text(Channel, 256) || Channel.Contains('\\') || Channel.Contains(':') || Channel.StartsWith('/') ||
        Channel.Contains("..", StringComparison.Ordinal) || EventId is < 0 or > 65535
        ? "Monitoring.Invalid" : base.Validate();
}

public class JournalSettings : OccurrenceSettings
{
    public string Pattern { get; set; } = "";
    public bool RegexMatch { get; set; }
    public Regex CreateRegex() => new(Pattern, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(100));
    public override string? Validate()
    {
        if (!Text(Pattern, 512)) return "Monitoring.InvalidPattern";
        if (RegexMatch)
        {
            try { _ = CreateRegex(); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { return "Monitoring.InvalidPattern"; }
        }
        return base.Validate();
    }
}

public sealed class LogPatternSettings : JournalSettings
{
    public string Path { get; set; } = "";
    public override string? Validate()
    {
        if (!Text(Path, 1024)) return "Monitoring.Invalid";
        var local = Path.StartsWith('/') || Path.Length > 3 && char.IsAsciiLetter(Path[0]) &&
            Path[1] == ':' && Path[2] is '/' or '\\';
        var end = Path.LastIndexOfAny(['/', '\\']);
        return !local || Path.StartsWith("//", StringComparison.Ordinal) || end == Path.Length - 1 ||
            Path.AsSpan(0, end).ContainsAny('*', '?') ? "Monitoring.Invalid" : base.Validate();
    }
}
