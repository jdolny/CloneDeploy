using System.Text.RegularExpressions;

namespace CloneDeploy_Agent.Contracts;

public abstract class MonitorSettings
{
    public abstract string? Validate();
    protected static bool Text(string? value, int max) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= max && !value.Any(char.IsControl);
}

public sealed class UsageSettings : MonitorSettings
{
    public int WarningPercent { get; set; } = 85;
    public int CriticalPercent { get; set; } = 95;
    public int RecoveryPercent { get; set; } = 75;
    public int DurationSeconds { get; set; } = 300;
    public int RecoverySeconds { get; set; } = 120;

    public override string? Validate()
    {
        if (RecoveryPercent < 0 || RecoveryPercent >= WarningPercent ||
            WarningPercent >= CriticalPercent || CriticalPercent > 100) return "Monitoring.Thresholds";
        return DurationSeconds is < 0 or > 86400 || RecoverySeconds is < 0 or > 86400 ? "Monitoring.Timing" : null;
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
    public override string? Validate() => !Text(Group, 256) || !(Added || Removed) ? "Monitoring.InvalidGroup" : base.Validate();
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
    public override string? Validate() => !Text(Channel, 256) || EventId is < 0 or > 65535
        ? "Monitoring.Invalid" : base.Validate();
}

public class JournalSettings : OccurrenceSettings
{
    public string Pattern { get; set; } = "";
    public bool RegexMatch { get; set; }
    public override string? Validate()
    {
        if (!Text(Pattern, 512)) return "Monitoring.InvalidPattern";
        if (RegexMatch)
        {
            try { _ = new Regex(Pattern, RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(100)); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { return "Monitoring.InvalidPattern"; }
        }
        return base.Validate();
    }
}

public sealed class LogPatternSettings : JournalSettings
{
    public string Path { get; set; } = "";
    public override string? Validate() => Text(Path, 1024) ? base.Validate() : "Monitoring.Invalid";
}
