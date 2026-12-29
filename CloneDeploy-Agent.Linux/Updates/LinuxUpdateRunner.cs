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

    internal async Task CollectAdvisoriesAsync(AgentInventory inventory, CancellationToken ct)
    {
        if (inventory.Software is not { } packages || !packages.Any(x => x.Linux?.Manager == "rpm")) return;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(60));
            if (manager is not ("dnf" or "dnf5")) throw new IOException("DNF unavailable.");
            var updates = await DnfAsync([manager == "dnf5" ? "advisory" : "updateinfo",
                "list", "--updates", "--security", "--with-cve"], false, deadline.Token);
            LinuxInventory.ApplyUpdates(packages, updates);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is IOException or InvalidDataException or System.ComponentModel.Win32Exception or OperationCanceledException)
        { inventory.Warnings.Add("DNF security advisories"); }
    }

    private async Task<string> DnfAsync(string[] args, bool install, CancellationToken ct)
    {
        try
        {
            return await invoke("/usr/bin/" + manager, ["-q", "--setopt=*.skip_if_unavailable=False", .. args], install, ct);
        }
        catch (LinuxTools.ToolExitException ex)
        {
            // Keep repository diagnostics local. Omit URLs, package arguments and control characters.
            var command = string.Join(" ", args.Where(a => a is "repoquery" or "--installed" or "--upgrades"
                or "--available" or "--security" or "list" or "--obsoletes" or "makecache" or "upgrade"));
            var error = System.Text.RegularExpressions.Regex.Replace(ex.Error, @"\S*://\S+", "[URL]",
                System.Text.RegularExpressions.RegexOptions.NonBacktracking);
            error = new string(error.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
            Console.Error.WriteLine($"{manager} {command} failed (exit {ex.Code}). {error}");
            throw;
        }
    }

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

    private sealed record Replacement(string Name, string Arch, string Version, string Previous, string PreviousArch);

    // In the C locale both DNF versions indent each replaced package beneath its
    // replacement. DNF 4 can wrap the version and repository onto subsequent lines.
    private static List<Replacement> ParseReplacements(string raw)
    {
        var result = new List<Replacement>();
        (string Name, string Arch, string Version)? candidate = null;
        var lines = raw.Split('\n');
        var section = false;
        var paired = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            if (line.Length == 0) continue;
            if (!section)
            {
                section = line.Trim().Equals("Obsoleting Packages", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            var indent = line.Length - line.TrimStart().Length;
            if (indent > 4) continue; // Wrapped repository column.
            var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var dot = fields[0].LastIndexOf('.');
            if (dot < 1 || dot == fields[0].Length - 1)
                throw new InvalidDataException("Unexpected DNF replacement package.");
            var name = fields[0][..dot];
            var arch = fields[0][(dot + 1)..];
            if (indent == 0)
            {
                if (candidate != null && !paired) throw new InvalidDataException("Missing replaced package.");
                if (fields.Length == 1 && i + 1 < lines.Length && lines[i + 1].StartsWith("     "))
                    fields = (line + " " + lines[++i]).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length < 2 || name.StartsWith('-') || name.IndexOfAny(['*', '?', '[', ']', ',']) >= 0)
                    throw new InvalidDataException("Invalid DNF replacement candidate.");
                candidate = (name, arch, fields[1]);
                paired = false;
            }
            else if (candidate is { } next)
            {
                result.Add(new(next.Name, next.Arch, next.Version, name, arch));
                paired = true;
            }
            else throw new InvalidDataException("Missing DNF replacement candidate.");
        }
        if (candidate != null && !paired || !section && !string.IsNullOrWhiteSpace(raw))
            throw new InvalidDataException("Incomplete DNF replacement list.");
        return result;
    }

    private async Task<List<LinuxPackageUpdate>> ScanWithRecoveryAsync(CancellationToken ct, List<Replacement> replacements)
    {
        try { return await ScanAsync(ct, replacements); }
        catch (LinuxTools.ToolExitException) when (manager is "dnf" or "dnf5" && !ct.IsCancellationRequested)
        {
            Console.Error.WriteLine($"{manager} cache-only scan failed. Refreshing metadata and retrying once.");
            replacements.Clear();
            await DnfAsync(["--refresh", "makecache"], false, ct);
            return await ScanAsync(ct, replacements);
        }
    }

    private async Task<List<LinuxPackageUpdate>> ScanAsync(CancellationToken ct, List<Replacement> replacements)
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
        // DNF can report upgrades without a matching installed name/architecture.
        // Keep the candidate and never borrow a version from a different architecture.
        const string unknown = "Unknown";
        var current = new Dictionary<(string Name, string Arch), string>();
        foreach (var row in await Query("--installed"))
        {
            var key = (row.Name, row.Arch);
            if (!current.TryAdd(key, row.Version) && current[key] != row.Version)
                current[key] = unknown;
        }
        if (current.Count == 0) throw new InvalidDataException("No installed RPM packages reported.");
        var upgrades = await Query("--upgrades");
        replacements.AddRange(ParseReplacements(await DnfAsync(
            ["--cacheonly", "--setopt=obsoletes=True", "list", "--obsoletes"], false, ct)));
        var previous = replacements.GroupBy(x => (x.Name, x.Arch, x.Version)).ToDictionary(g => g.Key, g =>
        {
            var sources = g.Select(x => (x.Previous, x.PreviousArch)).Distinct().Take(2).ToArray();
            if (sources.Length != 1) return unknown;
            var old = sources[0];
            return $"{old.Previous}.{old.PreviousArch} {current.GetValueOrDefault(old, unknown)}";
        });
        HashSet<(string, string)> security = [];
        try { security = (await Query("--upgrades", "--security")).Select(x => (x.Name, x.Arch)).ToHashSet(); }
        catch (IOException) { /* Repositories may not expose update advisories. */ }
        // An obsolete relationship alone is not evidence of a security advisory.
        HashSet<(string, string, string)> advisory = [];
        if (previous.Count > 0)
        {
            try
            {
                foreach (var names in previous.Keys.Select(x => x.Name).Distinct().Chunk(128))
                    advisory.UnionWith(await Query(["--available", "--security", .. names]));
            }
            catch (IOException) { /* Leave unclassified replacements out of security transactions. */ }
        }
        return upgrades.Union(previous.Keys).Select(x =>
        {
            var replacement = previous.TryGetValue(x, out var old);
            bool? secured = replacement
                ? advisory.Count == 0 ? null : advisory.Contains(x)
                : security.Count == 0 ? null : security.Contains((x.Name, x.Arch));
            return new LinuxPackageUpdate(x.Name, x.Arch, old ?? current.GetValueOrDefault((x.Name, x.Arch), unknown),
                x.Version, secured);
        }).ToList();
    }

    internal async Task<LinuxUpdateReport> RunAsync(LinuxUpdateSettings settings, CancellationToken ct)
    {
        if (settings.Validate() is { } error) throw new InvalidDataException(error);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(settings.Timeout));
        var token = timeout.Token;
        var phase = "Repository refresh";
        List<LinuxPackageUpdate>? pending = null;
        var transactionCompleted = false;
        LinuxUpdateReport Failure(string message)
        {
            if (!transactionCompleted) return new(manager, pending, RebootMarker(), false, message, []);
            var warning = $"Installation succeeded. Warning: {message} Previous update inventory retained.";
            Console.Error.WriteLine(warning);
            return new(manager, null, RebootMarker(), true, warning, []) { VerificationFailed = true };
        }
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
            var replacements = new List<Replacement>();
            pending = await ScanWithRecoveryAsync(token, replacements);
            if (pending.Count > 20000) { pending = null; return Failure("Package count exceeds the reporting limit."); }
            var selected = LinuxUpdateSettings.Names(settings.Packages);
            var excluded = LinuxUpdateSettings.Names(settings.Exclusions);
            var blocked = excluded.ToHashSet(StringComparer.Ordinal);
            foreach (var replacement in replacements)
                if (excluded.Contains(replacement.Previous) || settings.Mode == LinuxUpdateMode.Selected)
                    blocked.Add(replacement.Name);
            var eligible = pending.Where(x => !blocked.Contains(x.Name)).ToList();
            if (settings.Mode == LinuxUpdateMode.Security && eligible.Count > 0 && eligible.All(x => x.Security is null))
                return Failure("Security metadata unavailable. No packages installed.");
            if (settings.Mode == LinuxUpdateMode.Security && replacements.Count > 0)
            {
                var approved = eligible.Where(x => x.Security == true)
                    .Select(x => (x.Name, x.Architecture, x.Available)).ToHashSet();
                foreach (var replacement in replacements)
                    if (!approved.Contains((replacement.Name, replacement.Arch, replacement.Version)))
                        blocked.Add(replacement.Name);
                eligible.RemoveAll(x => blocked.Contains(x.Name));
            }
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
                    var args = new List<string> { "-y", $"--setopt=obsoletes={settings.Mode != LinuxUpdateMode.Selected}",
                        "--setopt=installonly_limit=0", "--setopt=*.metadata_expire=-1" };
                    args.AddRange(blocked.Select(x => "--exclude=" + x));
                    args.Add("upgrade");
                    if (settings.Mode == LinuxUpdateMode.Security) args.Add("--security");
                    if (settings.Mode == LinuxUpdateMode.Selected) args.AddRange(targets.Select(x => x.Name).Distinct());
                    await DnfAsync(args.ToArray(), true, token);
                }
                transactionCompleted = true;
                phase = "Post-install scan";
                pending = await ScanWithRecoveryAsync(token, []);
                phase = "Installed package verification";
                var current = await InstalledAsync(token);
                installed = before.Where(x => current.Contains((x.Name, x.Architecture, x.Available))).ToList();
            }
            if (pending.Count > 20000) { pending = null; return Failure("Package count exceeds the reporting limit."); }
            var detail = settings.Mode == LinuxUpdateMode.Scan ? $"{pending.Count} available" :
                $"{installed.Count} updated, {pending.Count} pending";
            phase = "Reboot check";
            return new(manager, pending, await LinuxReboot.RequiredAsync(manager, token), true, detail, installed);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return Failure($"{phase} timed out."); }
        catch (LinuxTools.ToolExitException ex)
        { return Failure($"{phase} failed (exit {ex.Code}). Check the agent and {manager} logs."); }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        { return Failure($"{phase} failed ({ex.GetType().Name}). Check package manager logs."); }
    }

    private bool? RebootMarker() => File.Exists("/run/reboot-required") ? true : manager == "apt" ? false : null;
}
