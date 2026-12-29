using System.Text.Json;
using System.Text.RegularExpressions;
using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data.Models;

namespace CloneDeploy_Server.Backend.Services;

internal sealed class LinuxPackages
{
    private readonly Dictionary<(string Distro, string Release, string Source), List<(string Id, LinuxRange Range)>> ranges = [];
    private readonly Dictionary<string, double?> scores = [];
    private readonly Dictionary<string, LinuxPackage> packages = new();

    internal async Task LoadAsync(IEnumerable<InstalledApp> inventory, AdvisorySource source, ILogger? logger, CancellationToken ct)
    {
        foreach (var app in inventory)
        {
            if (app.Platform != "Linux" || app.LinuxContext is not { } json || packages.ContainsKey(json)) continue;
            if (JsonSerializer.Deserialize<LinuxPackage>(json) is not { } package) continue;
            if (package is { Distribution: "ubuntu" or "debian", Manager: "dpkg" } or
                { Distribution: "rhel" or "rocky", Manager: "rpm" })
                packages.Add(json, package);
        }
        foreach (var package in packages.Values)
            if (package.Updates != null && package.Manager == "rpm")
                foreach (var update in package.Updates)
                    if (Valid(update)) scores.TryAdd(update.Cve, null);
        foreach (var group in packages.Values.Where(x => x.Manager == "dpkg").GroupBy(x => x.Distribution))
        {
            var keys = group.Select(x => (x.Release, x.Source)).ToHashSet();
            var feed = await source.LinuxAsync(group.Key == "ubuntu" ? "Ubuntu" : "Debian", logger, ct);
            foreach (var advisory in feed)
            foreach (var range in advisory.Ranges)
            {
                if (!keys.Contains((range.Release, range.Source))) continue;
                var key = (group.Key, range.Release, range.Source);
                if (!ranges.TryGetValue(key, out var list)) ranges[key] = list = [];
                var id = advisory.Id[(group.Key.Length + 1)..];
                list.Add((id, range));
                scores.TryAdd(id, null);
            }
        }
    }

    private static bool Valid(LinuxSecurityFix fix) => fix is { Version.Length: > 0, Cve: not null } &&
        Regex.IsMatch(fix.Cve, @"^CVE-[0-9]{4}-[0-9]{4,}\z");

    internal void Enrich(Advisory advisory)
    {
        if (scores.ContainsKey(advisory.Id)) scores[advisory.Id] = advisory.Score;
    }

    internal bool Evaluate(InstalledApp app, SoftwareAssessment row, HashSet<string> kev, Dictionary<string, double> epss,
        out List<Finding> confirmed)
    {
        confirmed = [];
        if (app.LinuxContext == null || !packages.TryGetValue(app.LinuxContext, out var package)) return false;
        var distro = package.Distribution switch { "ubuntu" => "Ubuntu", "debian" => "Debian", "rocky" => "Rocky Linux", _ => "RHEL" };
        var rpm = package.Manager == "rpm";
        row.Identification = rpm ? "DNF" : "OSV";
        row.IdentificationReason = $"{distro} {package.Release} {package.Codename} ({package.Architecture}). " +
            (rpm ? "Checked applicable security updates in enabled DNF repositories at inventory time."
                : $"Checked source package {package.Source} {package.SourceVersion} against distribution advisories.");
        var matches = new Dictionary<string, Finding>();
        void Add(string id, string? version)
        {
            if (matches.TryGetValue(id, out var prior) && (version == null ||
                prior.FixedVersion != null && LinuxVersion.Compare(prior.FixedVersion, version, rpm) >= 0)) return;
            matches[id] = new(id, scores.GetValueOrDefault(id), kev.Contains(id), epss.TryGetValue(id, out var p) ? p : null)
            {
                Kind = version == null ? MatchKind.LinuxPotential : MatchKind.LinuxUpdate,
                FixedVersion = version, LinuxReason = row.IdentificationReason
            };
        }
        if (rpm)
        {
            if (package.Updates == null)
            {
                row.IdentificationReason = "DNF security metadata was unavailable. Check repositories and collect inventory again.";
                return true;
            }
            if (package.Stale)
                row.IdentificationReason = $"{distro} {package.Release} ({package.Architecture}). DNF refresh failed. Showing the previous security updates for this unchanged package.";
            foreach (var update in package.Updates)
                if (Valid(update) && LinuxVersion.Compare(app.Version, update.Version, true) < 0) Add(update.Cve, update.Version);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(package.SourceVersion) ||
                !ranges.TryGetValue((package.Distribution, package.Release, package.Source), out var rules))
            {
                row.IdentificationReason += " No source package ranges available for this release.";
                return true;
            }
            foreach (var (id, range) in rules)
                if ((range.Start == "0" || LinuxVersion.Compare(package.SourceVersion, range.Start) >= 0) &&
                    (range.Fixed == null || LinuxVersion.Compare(package.SourceVersion, range.Fixed) < 0))
                    Add(id, range.Fixed);
        }
        confirmed = matches.Values.Where(x => x.HighConfidence).ToList();
        row.Status = !package.Stale && confirmed.Count == matches.Count ? "Matched" : "Partial";
        row.Findings = JsonSerializer.Serialize(matches.Values);
        return true;
    }
}
