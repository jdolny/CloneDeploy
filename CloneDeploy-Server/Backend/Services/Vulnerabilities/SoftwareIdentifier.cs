using System.Text.RegularExpressions;
using CloneDeploy_Agent.Contracts;
using static CloneDeploy_Server.Backend.Services.Scheduler.VulnerabilityTask;

namespace CloneDeploy_Server.Backend.Services;

public sealed record ProductIdentification(string Status, string Product, string Method, string Reason)
{
    public string? ComparisonVersion { get; init; }
    public string[] Targets { get; init; } = Product.Length == 0 ? [] : [Product];
}

public sealed class SoftwareIdentifier
{
    private readonly MappingCatalog _mappings;
    private readonly IReadOnlySet<string> _catalog;
    private readonly Dictionary<string, HashSet<string>> _candidates = new();
    private static readonly Regex Architecture = new(
        @"(?i)\s+\(?(?:x64|x86|64[- ]?bit|32[- ]?bit|amd64|arm64)(?: edition)?\)?$", RegexOptions.NonBacktracking);
    private static readonly Regex Release = new(
        @"(?i)(?:\s+[-–—:]\s*|\s+)(?:v(?:ersion)?\s*)?(?<release>\d{4}|\d+(?:\.\d+){1,3})\s*$", RegexOptions.NonBacktracking);

    public SoftwareIdentifier(IReadOnlySet<string> catalog, MappingCatalog mappings)
    {
        _mappings = mappings;
        _catalog = catalog;
        foreach (var id in catalog)
        {
            var parts = id.Split(':');
            if (parts.Length != 2) continue;
            var product = Normalize(parts[1]);
            if (product.Length == 0) continue;
            foreach (var alias in new[] { product, Normalize(parts[0]) + product })
            {
                if (!_candidates.TryGetValue(alias, out var options)) _candidates[alias] = options = [];
                options.Add(id);
            }
        }
    }

    public static string CleanName(string name) => Release.Replace(Architecture.Replace(name, ""), "").Trim();

    public ProductIdentification Identify(InstalledApp app, string? manual = null)
    {
        var automatic = Automatic(app);
        if (string.IsNullOrEmpty(manual)) return automatic;
        var detail = $" Automatic identification would return {automatic.Method}" +
            (automatic.Product == "" ? ". " : $" ({automatic.Product}). ") + automatic.Reason;
        if (manual == "-") return new("Excluded", "", "Manual", "An administrator excluded this application." + detail);
        return _catalog.Contains(manual)
            ? new ProductIdentification("Mapped", manual, "Manual", "An administrator selected this product." + detail)
                { ComparisonVersion = automatic.Targets.Contains(manual) ? automatic.ComparisonVersion : null }
            : new("Needs review", manual, "Manual", "The saved product is absent from the current advisory catalog." + detail);
    }

    private ProductIdentification Automatic(InstalledApp app)
    {
        var windows = app.Platform == "Windows";
        if (windows && (WindowsComponentInventory.IsFramework(app.PackageId) || WindowsComponentInventory.IsFeature(app.PackageId)))
            return new("Skipped", "", "Windows component",
                "Inventory confirms the component is installed. Determining exposure requires Windows servicing and patch information.");
        var decision = _mappings.Identify(app, _catalog);
        if (decision != null) return decision;

        var name = app.MatchingName;
        var raw = Normalize(name);
        var clean = windows ? CleanName(name) : name;
        var alias = Normalize(clean);
        var match = ByName(app, name, raw, false);
        if (match != null) return match;
        if (alias != raw && alias.Length != 0)
        {
            var fallback = ByName(app, clean, alias, true);
            if (fallback != null) return fallback;
        }
        var tried = raw == alias ? raw : $"{raw} and {alias}";
        return new("Unmatched", "", "Unmatched",
            $"No product or vendor plus product matched the normalized name {tried}. Try searching by vendor or product in Review.");
    }

    private ProductIdentification? ByName(InstalledApp app, string name, string alias, bool cleaned)
    {
        if (!_candidates.TryGetValue(alias, out var options)) return null;
        var matches = options.Where(x => VendorMatches(x, name, app.Publisher)).ToList();
        if (matches.Count != 1)
        {
            var why = matches.Count > 1 ? "More than one vendor and product combination matches." :
                string.IsNullOrWhiteSpace(app.Publisher) ? "The publisher is missing and the name does not identify a single vendor." :
                "The product name matches, but the inventory publisher does not match the catalog vendor.";
            return new("Needs review", string.Join(", ", options.Order().Take(5)), "Needs review", $"{why} Normalized name: {alias}.");
        }
        if (cleaned)
        {
            var conflict = VersionConflict(app);
            if (conflict != null) return new("Needs review", matches[0], "Needs review", conflict);
            return new("Matched", matches[0], "Name cleanup",
                $"Removing trailing architecture and release labels left “{name}”. The name and vendor identify one catalog product.");
        }
        return name != app.Name
            ? new("Matched", matches[0], "Package ID", $"The Windows package identifies “{name}”. The name and vendor match one product.")
            : new("Matched", matches[0], "Name and vendor", $"The normalized name “{alias}” and vendor identify one catalog product.");
    }

    internal static string? VersionConflict(InstalledApp app)
    {
        var release = Release.Match(Architecture.Replace(app.Name, "")).Groups["release"].Value;
        if (!release.Contains('.') || !Version.TryParse(release, out var embedded) ||
            !Version.TryParse(app.Version, out var installed)) return null;
        if (embedded.Major == installed.Major && embedded.Minor == installed.Minor &&
            (embedded.Build < 0 || embedded.Build == installed.Build) &&
            (embedded.Revision < 0 || embedded.Revision == installed.Revision)) return null;
        return $"The name contains {release}, but inventory reports {app.Version}. Check the product and version before mapping.";
    }
}
