using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Linux;

internal static partial class LinuxInventory
{
    internal static List<InventorySoftware> ParsePackages(string output, string? distro = null,
        string? release = null, string? codename = null, bool deb = true)
    {
        var packages = new List<InventorySoftware>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.TrimEnd('\r').Split('\t');
            if (fields.Length is not (3 or 6)) throw new InvalidDataException("Malformed package listing.");
            if (fields[0] != "installed") continue;
            if (fields[1].Length == 0 || fields[2].Length == 0) throw new InvalidDataException("Incomplete package.");
            var numbers = fields[2].Split(':').Last().Split('.', '-', '+', '~')
                .Take(4).Select(x => int.TryParse(x, out var n) ? n : 0).ToArray();
            LinuxPackage? linux = null;
            if (fields.Length == 6 && !string.IsNullOrEmpty(release) &&
                (deb ? distro is "ubuntu" or "debian" : distro is "rhel" or "rocky"))
            {
                var source = fields[3];
                if (!deb && source.EndsWith(".src.rpm", StringComparison.Ordinal))
                    source = source[..^8].Split('-') is { Length: > 2 } parts ? string.Join("-", parts[..^2]) : fields[1];
                linux = new(distro!, release, codename, deb ? "dpkg" : "rpm", fields[5], source, fields[4]);
            }
            packages.Add(new() { Name = fields[1], PackageId = !deb && linux != null ? $"{fields[1]}.{fields[5]}" : fields[1],
                Linux = linux, Version = fields[2], Major = numbers[0],
                Minor = numbers.ElementAtOrDefault(1), Build = numbers.ElementAtOrDefault(2), Revision = numbers.ElementAtOrDefault(3) });
        }
        if (packages.Count is 0 or > 20000) throw new InvalidDataException("Unusable package listing.");
        return packages.DistinctBy(p => (p.Name, p.Version, p.PackageId)).ToList();
    }

    internal static void ApplyUpdates(List<InventorySoftware> packages, string output)
    {
        // DNF resolves repository, module stream and architecture applicability.
        var fixes = new Dictionary<string, HashSet<LinuxSecurityFix>>();
        foreach (var line in output.Split('\n'))
        {
            var columns = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var cves = columns.Where(x => System.Text.RegularExpressions.Regex.IsMatch(x, @"^CVE-[0-9]{4}-[0-9]{4,}$")).ToArray();
            if (cves.Length == 0)
            {
                if (line.Contains("CVE-")) throw new InvalidDataException("Unexpected advisory format.");
                continue;
            }
            var nevra = columns.FirstOrDefault(x => !x.StartsWith("CVE-") && x.Count(c => c == '-') >= 2 && x.Contains('.'));
            if (nevra == null) throw new InvalidDataException("Missing package in advisory.");
            var arch = nevra.LastIndexOf('.');
            var last = nevra.LastIndexOf('-');
            var version = nevra.LastIndexOf('-', last - 1);
            if (version <= 0 || arch <= last) throw new InvalidDataException("Malformed package in advisory.");
            var id = nevra[..version] + nevra[arch..];
            if (!fixes.TryGetValue(id, out var list)) fixes[id] = list = [];
            foreach (var cve in cves) list.Add(new(cve, nevra[(version + 1)..arch]));
        }
        foreach (var package in packages)
            if (package.Linux is { Manager: "rpm" } linux)
                package.Linux = linux with { Updates = fixes.TryGetValue(package.PackageId!, out var list)
                    ? list.OrderBy(x => x.Cve).ThenBy(x => x.Version).ToArray() : [] };
    }
}
