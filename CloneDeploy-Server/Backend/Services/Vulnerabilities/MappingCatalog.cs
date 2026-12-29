using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace CloneDeploy_Server.Backend.Services;

// Trusted, versioned application data. Never execute a rule or contact a third-party matcher.
public sealed class MappingCatalog
{
    private record Catalog(int Schema, Definition[] Programs);
    private record VersionRule(string Source, string Pattern);
    private record Definition(string Id, string Platform, string? Name, string? Publisher, string? PackageId,
        string[]? Products, string? Skip, VersionRule? Version, int? MinimumMajor);
    private record Rule(Definition Data, Regex? Name, Regex? Publisher, Regex? Version);
    private readonly Rule[] _rules;
    public IEnumerable<string> Products => _rules.SelectMany(x => x.Data.Products ?? []);
    public static MappingCatalog Default { get; } = Load();
    public static MappingCatalog Empty { get; } = new([]);

    private MappingCatalog(Rule[] rules) => _rules = rules;

    private static MappingCatalog Load()
    {
        using var stream = typeof(MappingCatalog).Assembly.GetManifestResourceStream("CloneDeploy.CveMappings.json")
            ?? throw new InvalidDataException("Missing CVE mapping catalog.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    private static Regex? Pattern(string? value) => value == null ? null :
        new(@"\A(?:" + value + @")\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant |
            RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(100));

    public static MappingCatalog Parse(string json)
    {
        var catalog = JsonSerializer.Deserialize<Catalog>(json, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        });
        if (catalog is not { Schema: 1, Programs.Length: > 0 }) throw new InvalidDataException("Invalid CVE mapping catalog.");
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rules = new List<Rule>();
        foreach (var d in catalog.Programs)
        {
            var version = Pattern(d.Version?.Pattern);
            if (string.IsNullOrWhiteSpace(d.Id) || !ids.Add(d.Id) || d.Platform is not ("Windows" or "macOS" or "Linux") ||
                d.PackageId != null && string.IsNullOrWhiteSpace(d.PackageId) ||
                (d.PackageId == null && (string.IsNullOrWhiteSpace(d.Name) || string.IsNullOrWhiteSpace(d.Publisher))) ||
                (d.Skip == null ? d.Products is not { Length: > 0 } : string.IsNullOrWhiteSpace(d.Skip) || d.Products != null) ||
                d.Products?.Any(x => !Regex.IsMatch(x, @"\A[^:,\s*]+:[^:,\s*]+\z")) == true ||
                d.MinimumMajor is < 0 || d.Version != null && (d.Version.Source is not ("name" or "version") ||
                    version == null || !version.GetGroupNames().Contains("version")))
                throw new InvalidDataException($"Invalid CVE mapping '{d.Id}'.");
            rules.Add(new(d, Pattern(d.Name), Pattern(d.Publisher), version));
        }
        return new(rules.ToArray());
    }

    public ProductIdentification? Identify(InstalledApp app, IReadOnlySet<string> available)
    {
        try { return Match(app, available); }
        catch (RegexMatchTimeoutException) { return new("Needs review", "", "Needs review", "A local mapping timed out."); }
    }

    private ProductIdentification? Match(InstalledApp app, IReadOnlySet<string> available)
    {
        var store = app.Platform == "Windows" && Regex.IsMatch(app.PackageId, @"\A[A-Za-z0-9.-]+_[a-z0-9]{13}\z", RegexOptions.NonBacktracking);
        var candidates = _rules.Where(r => r.Data.Platform == app.Platform &&
            (r.Data.PackageId == null ? !store : r.Data.PackageId.Equals(app.PackageId, app.Platform == "Linux" ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)) &&
            r.Name?.IsMatch(app.Name) != false).ToArray();
        if (candidates.Length == 0) return null;
        var matches = candidates.Where(r => r.Publisher?.IsMatch(app.Publisher) != false).ToArray();
        // Some installers use the same name and publisher for different release tracks.
        if (matches.Length > 1)
        {
            matches = matches.Where(r => r.Version?.IsMatch(r.Data.Version!.Source == "name" ? app.Name : app.Version) != false).ToArray();
            if (matches.Length == 0)
                return new("Needs review", string.Join(", ", candidates.SelectMany(r => r.Data.Products ?? []).Distinct()),
                    "Needs review", "The version does not identify a known release track.");
        }
        if (matches.Length != 1)
            return new("Needs review", string.Join(", ", candidates.SelectMany(r => r.Data.Products ?? []).Distinct()),
                "Needs review", matches.Length == 0 ? "The publisher does not match the local catalog." : "Multiple local definitions match.");
        var rule = matches[0];
        var d = rule.Data;
        var why = $"Local rule {d.Id} matched " + (d.PackageId == null ? "the name and publisher." : $"package {d.PackageId}.");
        if (d.Skip != null) return new("Skipped", "", "Catalog exclusion", $"{why} {d.Skip}");
        var targets = d.Products!.Where(available.Contains).Distinct().ToArray();
        var product = string.Join(", ", targets);
        if (targets.Length == 0)
            return new("Needs review", string.Join(", ", d.Products!), "Needs review", $"{why} No target is in the advisory catalog.");
        var version = app.Version;
        if (rule.Version != null)
        {
            var source = d.Version!.Source == "name" ? app.Name : app.Version;
            version = rule.Version.Match(source).Groups["version"].Value;
            if (!AdvisoryRule.Numeric(version))
                return new("Needs review", product, "Needs review", $"{why} Unexpected version format.");
            why += $" Comparing {version} from the reported {d.Version.Source}.";
        }
        if (d.MinimumMajor is int minimum && (!Version.TryParse(version, out var v) || v.Major < minimum))
            return new("Needs review", product, "Needs review", $"{why} Expected major version {minimum} or newer.");
        // Check the full installer build before dropping packaging components for NVD.
        var reported = AdvisoryRule.Numeric(app.Version) ? app : app with { Version = version };
        if (d.Version?.Source != "name" && SoftwareIdentifier.VersionConflict(reported) is { } conflict)
            return new("Needs review", product, "Needs review", $"{why} {conflict}");
        return new("Matched", product, "Local catalog", why) { ComparisonVersion = version, Targets = targets };
    }
}
