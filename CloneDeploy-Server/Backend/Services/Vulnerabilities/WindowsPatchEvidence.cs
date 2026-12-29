using System.Text.RegularExpressions;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Server.Backend.Services;

// Retain a coherent, device-local snapshot. Never infer an installed KB from another device's catalog metadata.
public sealed record WindowsPatchEvidence(string Windows, string Architecture, string Build, int? Revision,
    string[]? Frameworks, string[] FrameworkKbs, string[] Installed, string[] Replaced, string[] Offered,
    string[] Pending, bool? Reboot, DateTime Collected, DateTime? Searched, bool Succeeded)
{
    public static WindowsPatchEvidence Capture(AgentInventory inventory)
    {
        var scan = inventory.WindowsUpdateScan!;
        var os = inventory.Os!;
        var caption = os.Caption ?? "";
        var server = Regex.Match(caption, @"\bWindows Server (2016|2019|2022|2025)\b", RegexOptions.IgnoreCase);
        var client = Regex.Match(caption, @"\bWindows (10|11)\b", RegexOptions.IgnoreCase);
        var windows = server.Success ? server.Value :
            client.Success && !string.IsNullOrWhiteSpace(os.ReleaseId) ? $"{client.Value} Version {os.ReleaseId}" : "";
        var arch = os.NativeArchitecture?.ToLowerInvariant() switch
        {
            "x64" => "x64-based", "arm64" => "ARM64-based", "x86" => "32-bit", _ => ""
        };
        var frameworks = inventory.Warnings.Contains(WindowsComponentInventory.FrameworkSection) ||
                         scan.BuildRevision == null && scan.FrameworkKbs == null ? null :
            inventory.Software?.Where(x => WindowsComponentInventory.IsFramework(x.PackageId))
                .Select(x => x.Name?.Split(' ').LastOrDefault() ?? "").Where(AdvisoryRule.Numeric).Distinct().ToArray();
        var updates = (inventory.WindowsUpdate ?? []).Where(u => u.Type == "Software").ToArray();
        var superseded = updates.Where(x => x.IsInstalled).SelectMany(x => x.SupersededUpdateIds ?? []).ToHashSet();
        var installed = new HashSet<string>();
        var replaced = new HashSet<string>();
        var offered = new HashSet<string>();
        var pending = new HashSet<string>();
        foreach (var update in updates)
        {
            var target = update.IsInstalled ? installed :
                Guid.TryParse(update.UpdateId, out var id) && superseded.Contains(id) ? replaced : offered;
            foreach (var value in update.KBArticleIds ?? [])
            {
                var kb = value.StartsWith("KB", StringComparison.OrdinalIgnoreCase) ? value[2..] : value;
                if (kb.Length is < 6 or > 8 || !kb.All(char.IsAsciiDigit)) continue;
                target.Add(kb);
                if (update.RebootRequired == true) pending.Add(kb);
            }
        }
        return new(windows, arch, os.BuildNumber ?? "", scan.BuildRevision, frameworks, scan.FrameworkKbs ?? [],
            installed.ToArray(), replaced.ToArray(), offered.ToArray(), pending.ToArray(), scan.RebootRequired,
            scan.CollectedAtUtc, scan.IsOnline ? scan.CollectedAtUtc : scan.LastSuccessfulSearchAtUtc, scan.Succeeded);
    }
}
