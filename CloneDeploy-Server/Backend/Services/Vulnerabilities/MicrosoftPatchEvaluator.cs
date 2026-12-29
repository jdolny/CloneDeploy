using System.Text.RegularExpressions;

namespace CloneDeploy_Server.Backend.Services;

public record PatchCheck(string Product, string Kb, string Status, string Reason, string[] Cves);
public record PatchResult(string Windows, string Build, DateTime Collected, List<PatchCheck> Checks, List<Finding> Missing)
{
    public Dictionary<string, PatchRisk> PotentialRisk { get; init; } = [];
}
public record PatchRisk(double? Score, bool Kev, double? Epss);
public record DevicePatchCheck(string Device, PatchCheck Check);

public sealed class MicrosoftPatchEvaluator
{
    private sealed record Target(string Windows, string? Architecture, string[] Frameworks, MicrosoftFix[] Fixes)
    {
        internal ILookup<string, string> Superseded { get; } = Fixes
            .SelectMany(f => f.Replaces.Select(old => (f.Kb, Old: old))).Distinct().ToLookup(x => x.Kb, x => x.Old);
        internal string[] Kbs { get; } = Fixes.Select(f => f.Kb).Distinct().ToArray();
    }
    private readonly ILookup<string, Target> _targets;

    public MicrosoftPatchEvaluator(IEnumerable<MicrosoftFix> fixes)
    {
        var targets = new List<Target>();
        foreach (var group in fixes.GroupBy(f => f.Product))
        {
            var match = Regex.Match(group.Key,
                @"^(?:Microsoft \.NET Framework (?<fx>[\d./ ]+(?:AND [\d./ ]+)?) on )?(?<os>Windows (?:1[01] version (?:\d{4}|\d{2}H[12])|Server (?:2016|2019|2022|2025)))(?: for (?<arch>x64-based|ARM64-based|32-bit) Systems)?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
            if (!match.Success) continue;
            var releases = match.Groups["fx"].Value.Split([" AND ", "/"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            targets.Add(new(match.Groups["os"].Value, match.Groups["arch"].Value, releases, group.ToArray()));
        }
        _targets = targets.ToLookup(x => x.Windows, StringComparer.OrdinalIgnoreCase);
    }

    private record Decision(MicrosoftFix Fix, string Status, string Reason);

    public PatchResult Evaluate(WindowsPatchEvidence e, DateTime now, HashSet<string> kev, Dictionary<string, double> epss)
    {
        var build = e.Revision.HasValue ? $"{e.Build}.{e.Revision}" : e.Build;
        var result = new PatchResult(e.Windows, build, e.Collected, [], []);
        var fresh = e.Collected >= now.AddDays(-7) && e.Collected <= now.AddMinutes(5);
        var decisions = new List<Decision>();
        var installed = e.Installed.ToHashSet();
        var offered = e.Offered.ToHashSet();
        foreach (var target in _targets[e.Windows])
        {
            var framework = target.Frameworks.Length > 0;
            if (!string.IsNullOrEmpty(target.Architecture) &&
                !target.Architecture.Equals(e.Architecture, StringComparison.OrdinalIgnoreCase)) continue;
            if (framework)
            {
                if (e.Frameworks == null || !target.Frameworks.Intersect(e.Frameworks).Any()) continue;
                // Combined rollups can have separate KBs for the same 3.5 runtime with different 4.x releases.
                if (target.Frameworks.Any(x => x.StartsWith("4.")) && e.Frameworks.Any(x => x.StartsWith("4.")) &&
                    !target.Frameworks.Intersect(e.Frameworks).Any(x => x.StartsWith("4."))) continue;
            }
            var evidence = new Dictionary<string, string>();
            var queue = new Queue<string>();
            foreach (var kb in target.Kbs)
            {
                if (installed.Contains(kb) || framework && e.FrameworkKbs.Contains(kb))
                    evidence[kb] = $"KB{kb} was reported installed.";
                else if (e.Replaced.Contains(kb))
                    evidence[kb] = $"Windows Update reports an installed replacement for KB{kb}.";
                else continue;
                if (!e.Pending.Contains(kb)) queue.Enqueue(kb);
            }
            while (queue.TryDequeue(out var newer))
                foreach (var older in target.Superseded[newer])
                    if (!e.Pending.Contains(older) && evidence.TryAdd(older, $"Microsoft lists KB{newer} as a replacement for KB{older}. {evidence[newer]}"))
                        queue.Enqueue(older);

            Decision Decide(MicrosoftFix f)
            {
                if (!fresh || e.Collected < f.ReleasedUtc)
                    return new(f, "Unknown", "Inventory is stale or predates the update.");
                if (e.Pending.Contains(f.Kb)) return new(f, "Pending reboot", $"Windows Update reports a restart for KB{f.Kb}.");
                if (e.Reboot != false)
                    return new(f, "Unknown", e.Reboot == true ? "A system restart is pending. Refresh inventory after restarting." : "Restart status is unavailable.");
                if (evidence.TryGetValue(f.Kb, out var reason)) return new(f, "Patched", reason);
                if (!framework && e.Revision.HasValue && Version.TryParse(f.FixedBuild, out var fix) &&
                    fix.Major == 10 && fix.Minor == 0 && fix.Revision >= 0 && fix.Build.ToString() == e.Build && e.Revision >= fix.Revision)
                    return new(f, "Patched", $"Windows build {build} meets Microsoft's fixed build {fix.Build}.{fix.Revision}.");
                if (!e.Succeeded || !e.Searched.HasValue || e.Searched < f.ReleasedUtc ||
                    e.Searched < now.AddDays(-7) || e.Searched > e.Collected.AddMinutes(5))
                    return new(f, "Unknown", "No recent successful Windows Update search after release.");
                if (offered.Contains(f.Kb))
                    return new(f, "Missing", $"Microsoft lists KB{f.Kb} for {f.Product}. Windows Update offered it as uninstalled on {e.Collected:yyyy-MM-dd} UTC.");
                return new(f, "Unknown", "No applicable update, installed replacement or comparable fixed Windows build was verified.");
            }
            decisions.AddRange(target.Fixes.Select(Decide));
        }

        // A single CVE may have several alternative fixes. Keep proof of a fix over an older outstanding offer.
        var applicable = decisions.GroupBy(d => (d.Fix.Cve, d.Fix.Product))
            .Select(group => group.MinBy(d => d.Status switch { "Patched" => 0, "Pending reboot" => 1, "Missing" => 2, _ => 3 })!)
            .ToArray();
        foreach (var group in applicable.GroupBy(d => (d.Fix.Product, d.Fix.Kb, d.Status, d.Reason)))
            result.Checks.Add(new(group.Key.Product, group.Key.Kb, group.Key.Status, group.Key.Reason,
                group.Select(d => d.Fix.Cve).Order().ToArray()));
        foreach (var decision in applicable.Where(d => d.Status == "Missing").DistinctBy(d => d.Fix.Cve))
        {
            var f = decision.Fix;
            result.Missing.Add(new(f.Cve, f.Score, kev.Contains(f.Cve), epss.TryGetValue(f.Cve, out var probability) ? probability : null)
                { Kind = MatchKind.MissingPatch, PatchReason = decision.Reason });
        }
        foreach (var decision in applicable.Where(d => d.Status is "Unknown" or "Pending reboot"))
        {
            var f = decision.Fix;
            result.PotentialRisk.TryAdd(f.Cve, new(f.Score, kev.Contains(f.Cve), epss.TryGetValue(f.Cve, out var probability) ? probability : null));
        }
        if (result.Checks.Count == 0)
            result.Checks.Add(new("Windows", "", "Unknown", "No supported Microsoft product match for this inventory.", []));
        if (e.Frameworks is { Length: > 0 } && !result.Checks.Any(x => x.Product.StartsWith("Microsoft .NET")))
            result.Checks.Add(new(".NET Framework", "", "Unknown", "The imported releases have no matching Framework rollup.", []));
        if (e.Frameworks == null)
            result.Checks.Add(new(".NET Framework", "", "Unknown", "Framework inventory was unavailable.", []));
        return result;
    }
}
