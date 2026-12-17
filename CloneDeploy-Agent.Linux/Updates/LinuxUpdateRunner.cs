using System.Text.Json;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Linux;

internal sealed class LinuxUpdateRunner(string manager, Func<string, string[], bool, CancellationToken, Task<string>> invoke)
{
    internal string Manager => manager;

    internal static string Detect()
    {
        if (File.Exists("/usr/bin/apt-get") && File.Exists("/var/lib/dpkg/status")) return "apt";
        if (File.Exists("/usr/bin/dnf5")) return "dnf5";
        if (File.Exists("/usr/bin/dnf")) return "dnf";
        return "unknown";
    }

    internal static LinuxUpdateSettings ReadSettings(JsonElement value)
    {
        if (!value.TryGetProperty("Mode", out _) || !value.TryGetProperty("Refresh", out _))
            throw new InvalidDataException("Missing Linux update operation.");
        var settings = value.Deserialize<LinuxUpdateSettings>() ?? throw new InvalidDataException("Missing settings.");
        if (settings.Validate() is { } error) throw new InvalidDataException(error);
        return settings;
    }

    private static readonly Lazy<string> AptScript = new(() =>
    {
        using var stream = typeof(LinuxUpdateRunner).Assembly.GetManifestResourceStream("apt_updates.py")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    private Task<string> AptAsync(LinuxUpdateMode mode, string[] packages, string[] excluded, CancellationToken ct) =>
        invoke("/usr/bin/python3", ["-I", "-c", AptScript.Value, mode.ToString(), string.Join(',', packages),
            string.Join(',', excluded)], mode != LinuxUpdateMode.Scan, ct);

    private Task<string> DnfAsync(string[] args, bool install, CancellationToken ct) =>
        invoke("/usr/bin/" + manager, ["-q", "--setopt=*.skip_if_unavailable=False", .. args], install, ct);

    internal static List<(string Name, string Arch, string Version)> ParseVersions(string raw)
    {
        var rows = new List<(string, string, string)>();
        foreach (var line in raw.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = line.Split('|');
            if (fields.Length != 3 || fields.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("Unexpected RPM query response.");
            rows.Add((fields[0], fields[1], fields[2]));
        }
        return rows;
    }

    private async Task<HashSet<(string, string, string)>> InstalledAsync(CancellationToken ct)
    {
        var raw = manager == "apt"
            ? await invoke("/usr/bin/dpkg-query", ["-W", "-f=${db:Status-Status}|${Package}|${Architecture}|${Version}\\n"], false, ct)
            : await invoke("/usr/bin/rpm", ["-qa", "--qf", "%{NAME}|%{ARCH}|%{EVR}\\n"], false, ct);
        if (manager == "apt")
            raw = string.Join("\n", raw.Split('\n').Where(x => x.StartsWith("installed|", StringComparison.Ordinal)).Select(x => x[10..]));
        var installed = ParseVersions(raw).ToHashSet();
        if (installed.Count == 0) throw new InvalidDataException("No installed packages found.");
        return installed;
    }

    private async Task<List<LinuxPackageUpdate>> ScanAsync(CancellationToken ct)
    {
        if (manager == "apt")
        {
            var json = await AptAsync(LinuxUpdateMode.Scan, [], [], ct);
            return JsonSerializer.Deserialize<List<LinuxPackageUpdate>>(json) ?? throw new InvalidDataException("Missing APT packages.");
        }

        async Task<List<(string Name, string Arch, string Version)>> Query(params string[] flags)
        {
            // DNF 4 appends a newline per package. DNF 5 uses the literal query format.
            var format = "%{name}|%{arch}|%{evr}" + (manager == "dnf5" ? "\\n" : "");
            var raw = await DnfAsync(["--cacheonly", "repoquery", "--latest-limit=1", "--queryformat=" + format, .. flags], false, ct);
            return ParseVersions(raw);
        }
        var current = (await Query("--installed")).ToDictionary(x => (x.Name, x.Arch), x => x.Version);
        if (current.Count == 0) throw new InvalidDataException("No installed RPM packages reported.");
        var upgrades = await Query("--upgrades");
        HashSet<(string, string)> security = [];
        try { security = (await Query("--upgrades", "--security")).Select(x => (x.Name, x.Arch)).ToHashSet(); }
        catch (IOException) { /* Repositories may not expose update advisories. */ }
        return upgrades.Distinct().Select(x => new LinuxPackageUpdate(x.Name, x.Arch, current[(x.Name, x.Arch)],
            x.Version, security.Count == 0 ? null : security.Contains((x.Name, x.Arch)))).ToList();
    }

    internal async Task<LinuxUpdateReport> RunAsync(LinuxUpdateSettings settings, CancellationToken ct)
    {
        if (settings.Validate() is { } error) throw new InvalidDataException(error);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(settings.Timeout));
        var token = timeout.Token;
        var phase = "Repository refresh";
        List<LinuxPackageUpdate>? pending = null;
        LinuxUpdateReport Failure(string message) => new(manager, pending, RebootMarker(), false, message, []);
        try
        {
            if (manager is not ("apt" or "dnf" or "dnf5")) return Failure("No supported package manager found.");
            if (settings.Refresh)
            {
                if (manager == "apt")
                    await invoke("/usr/bin/apt-get", ["-q", "-o", "APT::Update::Error-Mode=any", "update"], false, token);
                else await DnfAsync(["--refresh", "makecache"], false, token);
            }
            phase = "Package scan";
            pending = await ScanAsync(token);
            if (pending.Count > 20000) { pending = null; return Failure("Package count exceeds the reporting limit."); }
            var selected = LinuxUpdateSettings.Names(settings.Packages);
            var excluded = LinuxUpdateSettings.Names(settings.Exclusions);
            var eligible = pending.Where(x => !excluded.Contains(x.Name)).ToList();
            if (settings.Mode == LinuxUpdateMode.Security && eligible.Count > 0 && eligible.All(x => x.Security is null))
                return Failure("Security metadata unavailable. No packages installed.");
            var targets = eligible.Where(x => settings.Mode switch
            {
                LinuxUpdateMode.All => true,
                LinuxUpdateMode.Selected => selected.Contains(x.Name),
                LinuxUpdateMode.Security => x.Security == true,
                _ => false
            }).ToList();
            List<LinuxPackageUpdate> installed = [];
            if (targets.Count > 0)
            {
                phase = "Package installation";
                var before = pending;
                pending = null;
                if (manager == "apt") await AptAsync(settings.Mode, selected, excluded, token);
                else
                {
                    var args = new List<string> { "-y", "--setopt=obsoletes=False", "--setopt=installonly_limit=0",
                        "--setopt=*.metadata_expire=-1" };
                    args.AddRange(excluded.Select(x => "--exclude=" + x));
                    args.Add("upgrade");
                    if (settings.Mode == LinuxUpdateMode.Security) args.Add("--security");
                    if (settings.Mode == LinuxUpdateMode.Selected) args.AddRange(targets.Select(x => x.Name).Distinct());
                    await DnfAsync(args.ToArray(), true, token);
                }
                phase = "Post-install scan";
                pending = await ScanAsync(token);
                var current = await InstalledAsync(token);
                installed = before.Where(x => current.Contains((x.Name, x.Architecture, x.Available))).ToList();
            }
            if (pending.Count > 20000) { pending = null; return Failure("Package count exceeds the reporting limit."); }
            var detail = settings.Mode == LinuxUpdateMode.Scan ? $"{pending.Count} available" :
                $"{installed.Count} updated, {pending.Count} pending";
            return new(manager, pending, await LinuxReboot.RequiredAsync(manager, token), true, detail, installed);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return Failure($"{phase} timed out."); }
        catch (LinuxTools.ToolExitException ex)
        { return Failure($"{phase} failed (exit {ex.Code}). Check {manager} logs and package manager locks."); }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        { return Failure($"{phase} failed ({ex.GetType().Name}). Check package manager logs."); }
    }

    private bool? RebootMarker() => File.Exists("/run/reboot-required") ? true : manager == "apt" ? false : null;
}
