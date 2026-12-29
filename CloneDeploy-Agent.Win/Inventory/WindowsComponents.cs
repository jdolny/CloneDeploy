using CloneDeploy_Agent.Contracts;
using Microsoft.Win32;

namespace CloneDeploy_Agent;

internal static class WindowsComponents
{
    internal static string[] FrameworkUpdates()
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var updates = machine.OpenSubKey(@"SOFTWARE\Microsoft\Updates");
        if (updates == null) return [];
        var ids = new HashSet<string>();
        foreach (var name in updates.GetSubKeyNames().Where(n => n.Contains(".NET Framework", StringComparison.OrdinalIgnoreCase)))
        {
            using var product = updates.OpenSubKey(name);
            foreach (var key in product?.GetSubKeyNames() ?? [])
                if (key.StartsWith("KB", StringComparison.OrdinalIgnoreCase) && key.Length is >= 8 and <= 10 &&
                    key[2..].All(char.IsAsciiDigit)) ids.Add(key[2..]);
        }
        return ids.ToArray();
    }

    internal static List<InventorySoftware> Frameworks()
    {
        var result = new List<InventorySoftware>();
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var ndp = machine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP");
        if (ndp == null) return result;

        void Read(string path, string id)
        {
            using var key = ndp.OpenSubKey(path);
            if (key?.GetValue("Install") is not 1) return;
            if (key.GetValue("Version") is not string raw || !Version.TryParse(raw, out var version))
                throw new InvalidDataException($"Missing .NET Framework version for {id}.");
            var release = id == "3.5" ? "3.5" : FrameworkRelease(key.GetValue("Release") as int? ?? 0);
            result.Add(new InventorySoftware
            {
                Name = $"Microsoft .NET Framework {release}",
                Publisher = "Microsoft Corporation",
                PackageId = WindowsComponentInventory.FrameworkPrefix + id,
                Version = raw, Major = version.Major, Minor = version.Minor,
                Build = Math.Max(0, version.Build), Revision = Math.Max(0, version.Revision)
            });
        }

        Read("v3.5", "3.5");
        Read(@"v4\Full", "4");
        return result;
    }

    // Microsoft documents minimum Release values. The Version value is a separate servicing build.
    // https://learn.microsoft.com/dotnet/framework/install/how-to-determine-which-versions-are-installed
    internal static string FrameworkRelease(int release) => release switch
    {
        >= 533320 => "4.8.1",
        >= 528040 => "4.8",
        >= 461808 => "4.7.2",
        >= 461308 => "4.7.1",
        >= 460798 => "4.7",
        >= 394802 => "4.6.2",
        >= 394254 => "4.6.1",
        >= 393295 => "4.6",
        >= 379893 => "4.5.2",
        >= 378675 => "4.5.1",
        >= 378389 => "4.5",
        _ => "4.0"
    };

    internal static List<InventorySoftware> Features(CancellationToken ct)
    {
        var result = new List<InventorySoftware>();
        foreach (var row in Wmi.Query("SELECT Name, Caption FROM Win32_OptionalFeature WHERE InstallState = 1",
                     timeout: TimeSpan.FromSeconds(20)))
        {
            ct.ThrowIfCancellationRequested();
            var id = Convert.ToString(row["Name"])?.Trim();
            // NetFx3 is inventoried above with its actual runtime version.
            if (string.IsNullOrEmpty(id) || id.Equals("NetFx3", StringComparison.OrdinalIgnoreCase)) continue;
            var caption = Convert.ToString(row["Caption"])?.Trim();
            var label = string.IsNullOrEmpty(caption) || id.Equals(caption, StringComparison.OrdinalIgnoreCase)
                ? id : $"{caption} ({id})";
            result.Add(new InventorySoftware
            {
                Name = $"Windows feature: {label}",
                Publisher = "Microsoft Corporation",
                PackageId = WindowsComponentInventory.FeaturePrefix + id,
                Version = ""
            });
        }
        return result;
    }
}
