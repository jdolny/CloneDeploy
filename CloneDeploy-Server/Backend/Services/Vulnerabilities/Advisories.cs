using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace CloneDeploy_Server.Backend.Services;

public enum MatchKind { Unassessed, NoMatch, Unrestricted, VersionScheme, Conditional, Range, Exact, MissingPatch, UnverifiedPatch, LinuxUpdate, LinuxPotential }

public record AdvisoryRule(string Product, string Target, string Version, string? Start, bool IncludeStart,
    string? End, bool IncludeEnd, bool Conditional)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool VendorStart { get; init; }

    public MatchKind Evaluate(string version, string platform)
    {
        if (Target != "*" && !Target.Equals(platform, StringComparison.OrdinalIgnoreCase)
            && !(platform == "macOS" && Target is "mac_os_x" or "macos"))
            return Target is "windows" or "linux" or "mac_os_x" or "macos" or "android" or "ios"
                ? MatchKind.NoMatch : MatchKind.Unassessed;
        if (string.IsNullOrWhiteSpace(version)) return MatchKind.Unassessed;
        if (Version != "*")
        {
            if (Version == "-" || Version.Contains('*') || Version.Contains('?')) return MatchKind.Unassessed;
            if (!version.Equals(Version, StringComparison.OrdinalIgnoreCase))
                return Numeric(version) && Numeric(Version) ? MatchKind.NoMatch : MatchKind.Unassessed;
        }
        if (Start != null || End != null)
        {
            if (!Numeric(version) || Start != null && !Numeric(Start) || End != null && !Numeric(End))
                return MatchKind.Unassessed;
            // A year-based limit (2022.x) must not automatically include an unrelated
            // short major (26.x). Matching bounds supplied by the vendor take precedence.
            if (Start == null && End != null && DifferentSchemes(version, End) && Compare(version, End) < 0)
                return MatchKind.VersionScheme;
            if (End == null && Start != null && DifferentSchemes(version, Start) && Compare(version, Start) > 0)
                return MatchKind.VersionScheme;
            if (Start != null && Compare(version, Start) < (IncludeStart ? 0 : 1)) return MatchKind.NoMatch;
            if (End != null && Compare(version, End) > (IncludeEnd ? 0 : -1)) return MatchKind.NoMatch;
        }

        // A product-only wildcard provides no evidence for a specific installed version.
        if (Conditional) return MatchKind.Conditional;
        if (Version != "*") return MatchKind.Exact;
        return Start == null && End == null ? MatchKind.Unrestricted : MatchKind.Range;
    }

    public string DescribeVersion()
    {
        var criteria = new List<string>();
        if (Version != "*") criteria.Add($"exactly {Version}");
        if (Start != null) criteria.Add($"{(IncludeStart ? "at least" : "after")} {Start}");
        if (End != null) criteria.Add($"{(IncludeEnd ? "through" : "before")} {End}");
        return criteria.Count == 0 ? "any version (no limits supplied)" : string.Join(" and ", criteria);
    }

    private static bool DifferentSchemes(string left, string right)
    {
        var a = int.Parse(left.Split('.')[0]);
        var b = int.Parse(right.Split('.')[0]);
        return (a is >= 1900 and <= 2199 && b is > 0 and < 1000) ||
               (b is >= 1900 and <= 2199 && a is > 0 and < 1000);
    }

    internal static bool Numeric(string value) => value.Length is > 0 and < 100 &&
        value.Split('.').All(x => x.All(char.IsAsciiDigit) && int.TryParse(x, out _));

    internal static int Compare(string left, string right)
    {
        var a = left.Split('.');
        var b = right.Split('.');
        for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var diff = int.Parse(a.ElementAtOrDefault(i) ?? "0").CompareTo(int.Parse(b.ElementAtOrDefault(i) ?? "0"));
            if (diff != 0) return diff;
        }
        return 0;
    }
}

public record Advisory(string Id, double? Score, List<AdvisoryRule> Rules, DateOnly? Published = null)
{
    [JsonIgnore] public string? VendorAdvisory { get; init; }
    [JsonIgnore] public string? Description { get; init; }
    [JsonIgnore] public string[] Products { get; init; } = [];
    [JsonIgnore] public bool Rejected { get; init; }
}
public record Finding(string Id, double? Score, bool Kev, double? Epss)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PatchReason { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FixedVersion { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LinuxReason { get; init; }
    public string? ComparisonVersion { get; init; }
    public MatchKind Kind { get; init; }
    public AdvisoryRule? Evidence { get; init; }
    [JsonIgnore] public bool HighConfidence => Kind is MatchKind.Exact or MatchKind.Range or MatchKind.MissingPatch or MatchKind.LinuxUpdate;
    [JsonIgnore] public bool Potential => Kind is MatchKind.Unrestricted or MatchKind.Conditional or MatchKind.VersionScheme or MatchKind.UnverifiedPatch or MatchKind.LinuxPotential;
    [JsonIgnore] public string Confidence => HighConfidence ? "High" : Kind == MatchKind.Unassessed ? "Pending" : "Low";

    public string Explain(InstalledApp app, bool excluded = false)
    {
        if (Kind == MatchKind.LinuxUpdate) return $"{app.Name} {app.Version}. {LinuxReason} Fixed in {FixedVersion}.";
        if (Kind == MatchKind.LinuxPotential) return $"{app.Name} {app.Version}. {LinuxReason} The affected range has no published fix. Review the distribution advisory.";
        if (Kind == MatchKind.UnverifiedPatch) return $"{PatchReason} A missing security update has not been confirmed. Excluded from detected totals and digests.";
        if (Kind == MatchKind.MissingPatch) return $"{app.Name} {app.Version}. {PatchReason} This indicates a missing applicable security update. Feature exposure is not verified.";
        var installed = $"{app.Name} {app.Version} on {app.Platform}";
        if (ComparisonVersion != null) installed += $" (compared as {ComparisonVersion})";
        if (Evidence == null) return $"{installed} was evaluated before confidence was recorded. Run Update vulnerability database to refresh it.";
        var reason = Kind switch
        {
            MatchKind.Exact => "The installed version matches the exact version listed by NVD.",
            MatchKind.Range => "The installed version falls within the published affected range.",
            MatchKind.VersionScheme => "The advisory and installed version appear to use different numbering schemes. Numeric ordering alone cannot confirm this match.",
            MatchKind.Conditional => "The advisory requires additional conditions, such as a particular edition, architecture or configuration, that inventory could not verify.",
            _ => "The product matches, but the advisory gives no version boundaries. It may refer to a different generation of this product."
        };
        var scope = excluded ? "Manually excluded from active totals and digests for this device." : HighConfidence ? "Included in dashboard totals and eligible for digests." :
            "Excluded from dashboard totals and digests.";
        var source = Evidence.VendorStart ? "NVD with the vendor's lower bound" : "NVD";
        var package = app.PackageId == "" ? "" : $" ({app.PackageId})";
        return $"{installed}{package} matches {Evidence.Product}. {source} lists {Evidence.DescribeVersion()} for " +
            $"{(Evidence.Target == "*" ? "any platform" : Evidence.Target)}. {reason} {scope}";
    }

    [JsonIgnore] public string Severity => Score switch { >= 9 => "Critical", >= 7 => "High", >= 4 => "Medium", null => "Unknown", _ => "Low" };
}

// Materialize only application criteria, one NVD record at a time.
internal sealed class AdvisoryConverter(bool intelligence = false) : JsonConverter<Advisory>
{
    public override Advisory Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        var cve = doc.RootElement.GetProperty("cve");
        var id = cve.GetProperty("id").GetString()!;
        if (!Regex.IsMatch(id, @"^CVE-\d{4}-\d+$")) throw new InvalidDataException("Invalid CVE identifier.");
        var rules = new List<AdvisoryRule>();
        HashSet<string>? products = intelligence ? [] : null;
        double? score = null;
        if (cve.TryGetProperty("metrics", out var metrics))
            foreach (var field in new[] { "cvssMetricV40", "cvssMetricV31", "cvssMetricV30", "cvssMetricV2" })
                if (metrics.TryGetProperty(field, out var values) && values.GetArrayLength() > 0)
                {
                    score = values[0].GetProperty("cvssData").GetProperty("baseScore").GetDouble();
                    break;
                }
        if (Text(cve, "vulnStatus") != "Rejected" && cve.TryGetProperty("configurations", out var configs))
            foreach (var config in configs.EnumerateArray())
            foreach (var node in config.GetProperty("nodes").EnumerateArray())
            {
                if (!node.TryGetProperty("cpeMatch", out var matches)) continue;
                foreach (var match in matches.EnumerateArray())
                {
                    if (!match.GetProperty("vulnerable").GetBoolean()) continue;
                    var c = Text(match, "criteria")!.Split(':');
                    if (c.Length != 13 || c[3] == "*" || c[4] == "*") continue;
                    products?.Add($"{c[3]}:{c[4]}");
                    if (intelligence || c[2] != "a") continue;
                    var conditional = Complex(config) || Complex(node) || c[6] != "*" || c[7] != "*" ||
                        c[8] != "*" || c[9] != "*" || c[11] != "*" || c[12] != "*";
                    rules.Add(new($"{c[3]}:{c[4]}", c[10], c[5],
                        Text(match, "versionStartIncluding") ?? Text(match, "versionStartExcluding"),
                        Text(match, "versionStartIncluding") != null,
                        Text(match, "versionEndIncluding") ?? Text(match, "versionEndExcluding"),
                        Text(match, "versionEndIncluding") != null, conditional));
                }
            }
        DateOnly? published = cve.TryGetProperty("published", out var date) && date.TryGetDateTime(out var timestamp)
            ? DateOnly.FromDateTime(timestamp) : null;
        var result = new Advisory(id, score, rules, published);
        if (!intelligence) return result;
        string? description = null;
        if (cve.TryGetProperty("descriptions", out var descriptions))
            foreach (var entry in descriptions.EnumerateArray())
                if (Text(entry, "lang") == "en") { description = Text(entry, "value"); break; }
        string? vendorLink = null;
        if (cve.TryGetProperty("references", out var references))
            foreach (var reference in references.EnumerateArray())
                if (reference.TryGetProperty("tags", out var tags) && tags.EnumerateArray().Any(tag => tag.GetString() == "Vendor Advisory") &&
                    Uri.TryCreate(Text(reference, "url"), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
                    !uri.IsLoopback && uri.UserInfo.Length == 0)
                {
                    vendorLink = uri.AbsoluteUri;
                    break;
                }
        return result with { Products = products!.ToArray(), Description = description, VendorAdvisory = vendorLink,
            Rejected = Text(cve, "vulnStatus") == "Rejected" };
    }

    private static bool Complex(JsonElement item) => Text(item, "operator") == "AND" ||
        item.TryGetProperty("negate", out var negate) && negate.GetBoolean();
    private static string? Text(JsonElement item, string key) => item.TryGetProperty(key, out var value) ? value.GetString() : null;
    public override void Write(Utf8JsonWriter writer, Advisory value, JsonSerializerOptions options) => throw new NotSupportedException();
}
