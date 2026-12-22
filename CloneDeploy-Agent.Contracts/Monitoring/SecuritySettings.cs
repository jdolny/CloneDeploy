using System.Net;
using System.Text.RegularExpressions;

namespace CloneDeploy_Agent.Contracts;

public sealed class SnapshotSettings : ConditionSettings
{
    public bool Added { get; set; } = true;
    public bool Modified { get; set; } = true;
    public bool Removed { get; set; } = true;
    public string Exclude { get; set; } = "";
    public Regex? Exclusion() => string.IsNullOrWhiteSpace(Exclude) ? null : DetectionMatcher.Expression(Exclude);
    public override string? Validate()
    {
        if (!(Added || Modified || Removed) || Exclude == null || Exclude.Length > 512) return "Monitoring.Invalid";
        try { _ = Exclusion(); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { return "Monitoring.InvalidPattern"; }
        return base.Validate();
    }
}

public enum DetectionGroup { All, SourceIp, Username }
public enum WebLogFormat { Combined, Iis, Raw }
public enum WebField { Request, Status, UserAgent }
public interface IDetection
{
    string Preset { get; set; }
    bool Authentication { get; set; }
    DetectionGroup GroupBy { get; set; }
    string Exclude { get; set; }
}

public sealed class SecurityEventSettings : EventCheckSettings, IDetection
{
    public bool Authentication { get; set; }
    public string Preset { get; set; } = "";
    public DetectionGroup GroupBy { get; set; }
    public string Exclude { get; set; } = "";
    public string Field { get; set; } = "";
    public string Pattern { get; set; } = "";
    public override string? Validate() => base.Validate() ?? DetectionMatcher.Validate(this);
}

public sealed class SecurityJournalSettings : JournalSettings, IDetection
{
    public bool Authentication { get; set; }
    public string Preset { get; set; } = "";
    public DetectionGroup GroupBy { get; set; }
    public string Exclude { get; set; } = "";
    public string Identifier { get; set; } = "";
    public override string? Validate() => base.Validate() ?? DetectionMatcher.Validate(this);
}

public sealed class SecurityWebSettings : LogPatternSettings, IDetection
{
    public bool Authentication { get; set; }
    public string Preset { get; set; } = "";
    public DetectionGroup GroupBy { get; set; }
    public string Exclude { get; set; } = "";
    public WebLogFormat Format { get; set; }
    public WebField Field { get; set; }
    public override string? Validate() => base.Validate() ?? DetectionMatcher.Validate(this);
}

// Run the same bounded expressions for the local collector and the editor's sample test.
public sealed class DetectionMatcher
{
    private readonly IDetection rule;
    private readonly Regex? regex;
    private readonly HashSet<string> excluded;
    public static Regex Expression(string text) => new(text, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(100));

    public DetectionMatcher(IDetection detection)
    {
        rule = detection;
        excluded = detection.Exclude.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(v => IPAddress.TryParse(v, out var ip) ? ip.ToString() : v).ToHashSet(StringComparer.OrdinalIgnoreCase);
        regex = detection switch
        {
            SecurityEventSettings e when e.Pattern.Length > 0 => Expression(e.Pattern),
            JournalSettings { RegexMatch: true } j => j.CreateRegex(),
            _ => null
        };
    }

    public static string? Validate(IDetection d)
    {
        if (d.Preset == null || d.Preset.Length > 100 || !Enum.IsDefined(d.GroupBy) || d.Exclude == null ||
            d.Exclude.Length > 1024 || d.Exclude.Any(char.IsControl) ||
            d is SecurityWebSettings w && (!Enum.IsDefined(w.Format) || !Enum.IsDefined(w.Field)) ||
            d is SecurityEventSettings e && (e.Field == null || e.Pattern == null || e.Pattern.Length > 512 ||
                e.Field.Length > 128 || (e.Field.Length == 0) != (e.Pattern.Length == 0)) ||
            d is SecurityJournalSettings j && (j.Identifier == null || j.Identifier.Length > 100 || j.Identifier.Any(char.IsControl)))
            return "Monitoring.Invalid";
        try
        {
            var matcher = new DetectionMatcher(d);
            if (d.GroupBy != DetectionGroup.All && (d is SecurityJournalSettings or SecurityWebSettings { Format: WebLogFormat.Raw }) &&
                matcher.regex?.GetGroupNames().Contains(d.GroupBy == DetectionGroup.Username ? "user" : "ip") != true)
                return "Monitoring.MissingCapture";
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { return "Monitoring.InvalidPattern"; }
        return null;
    }

    private string? Key(string? address, string? username)
    {
        var ip = IPAddress.TryParse(address, out var parsed) ? parsed.ToString() : null;
        var user = username is { Length: > 0 and <= 128 } && username != "-" && !username.Any(char.IsControl) ? username : null;
        if (ip != null && excluded.Contains(ip) || user != null && excluded.Contains(user)) return null;
        return rule.GroupBy switch { DetectionGroup.SourceIp => ip, DetectionGroup.Username => user, _ => "*" };
    }

    public string? Event(IReadOnlyDictionary<string, string> fields)
    {
        var e = (SecurityEventSettings)rule;
        if (regex != null && (!fields.TryGetValue(e.Field, out var text) || !regex.IsMatch(text))) return null;
        return Key(fields.GetValueOrDefault("IpAddress") ?? fields.GetValueOrDefault("ClientAddress"),
            fields.GetValueOrDefault("TargetUserName") ?? fields.GetValueOrDefault("SubjectUserName"));
    }

    private static readonly Regex Combined = Expression(
        """^(?<ip>\S+) \S+ (?<user>\S+) \[[^\]]+\] "\S+ (?<request>[^" ]+)[^"]*" (?<status>[0-9]{3}) \S+(?: "[^"]*" "(?<agent>[^"]*)")?""");

    public string? Line(string line)
    {
        var pattern = (JournalSettings)rule;
        string? ip = null, user = null;
        var text = line;
        if (rule is SecurityWebSettings web && web.Format != WebLogFormat.Raw)
        {
            string request, status, agent;
            if (web.Format == WebLogFormat.Iis)
            {
                // Default W3C field order including referer, substatus, Win32 status and time taken.
                if (line.StartsWith('#')) return null;
                var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (f.Length != 15) return null;
                (ip, user, request, agent, status) = (f[8], f[7], f[4] + "?" + f[5], f[9], f[11]);
            }
            else
            {
                var m = Combined.Match(line);
                if (!m.Success) return null;
                (ip, user, request, agent, status) = (m.Groups["ip"].Value, m.Groups["user"].Value,
                    m.Groups["request"].Value, m.Groups["agent"].Value, m.Groups["status"].Value);
            }
            text = web.Field switch { WebField.Status => status, WebField.UserAgent => agent,
                _ => Uri.UnescapeDataString(request.Replace('+', ' ')) };
        }
        if (regex == null) return text.Contains(pattern.Pattern, StringComparison.Ordinal) ? Key(ip, user) : null;
        var match = regex.Match(text);
        return match.Success ? Key(ip ?? match.Groups["ip"].Value, user ?? match.Groups["user"].Value) : null;
    }
}
