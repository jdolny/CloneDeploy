using System.Text.RegularExpressions;

namespace CloneDeploy_Agent.Contracts;

public enum LinuxUpdateMode { Scan = 0, All = 1, Security = 2, Selected = 3 }

public sealed record LinuxUpdateSettings(LinuxUpdateMode Mode, string Packages, string Exclusions, bool Refresh, int Timeout)
{
    public static string[] Names(string text) => text.Split([',', ' ', '\n', '\r', '\t'],
        StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToArray();

    public string? Validate()
    {
        if (!Enum.IsDefined(Mode) || Timeout is < 1 or > 1440) return "Choose a valid operation and timeout (1–1440 minutes).";
        if (Packages is null || Exclusions is null || Packages.Length > 8192 || Exclusions.Length > 8192)
            return "Package lists cannot exceed 8192 characters.";
        var selected = Names(Packages);
        var excluded = Names(Exclusions);
        if (Mode == LinuxUpdateMode.Selected && selected.Length == 0) return "Select at least one package.";
        if (selected.Concat(excluded).Any(x => !Regex.IsMatch(x, @"\A[A-Za-z0-9][A-Za-z0-9.+_-]{0,199}\z")))
            return "Enter exact package names separated by commas or whitespace.";
        if (Mode == LinuxUpdateMode.Selected && selected.Intersect(excluded).Any())
            return "A selected package cannot also be excluded.";
        return null;
    }
}

public sealed record LinuxPackageUpdate(string Name, string Architecture, string Installed, string Available, bool? Security);
public sealed record LinuxUpdateReport(string Manager, List<LinuxPackageUpdate>? Pending, bool? RebootRequired,
    bool Success, string Detail, List<LinuxPackageUpdate> Installed)
{
    public bool VerificationFailed { get; init; }
    public DateTime CollectedAtUtc { get; init; } = DateTime.UtcNow;
}
