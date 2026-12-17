using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Linux;

internal static class LinuxInventory
{
    private static string? Read(string path)
    {
        try { return File.ReadAllText(path).Trim().TrimEnd('\0'); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static string? Field(string? text, string key, char separator)
    {
        foreach (var line in (text ?? "").Split('\n'))
        {
            var parts = line.Split(separator, 2);
            if (parts.Length == 2 && parts[0].Trim() == key) return parts[1].Trim().Trim('"', '\'');
        }
        return null;
    }

    private static int Units(long value, long divisor) => (int)Math.Clamp(value / divisor, 0, int.MaxValue);

    public static async Task<AgentInventory> CollectAsync(CancellationToken ct)
    {
        const string dmi = "/sys/class/dmi/id/";
        var release = Read("/etc/os-release") ?? Read("/usr/lib/os-release");
        var cpu = Read("/proc/cpuinfo");
        var memory = Field(Read("/proc/meminfo"), "MemTotal", ':')?.Split(' ')[0];
        var arch = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();
        var inventory = new AgentInventory
        {
            HardwareUuid = LinuxEnrollmentClient.ReadHardwareUuid(),
            ComputerSystem = new()
            {
                Name = Environment.MachineName, Manufacturer = Read(dmi + "sys_vendor"),
                Model = Read(dmi + "product_name") ?? Read("/proc/device-tree/model"),
                Memory = long.TryParse(memory, out var kb) ? Units(kb, 1024) : 0
            },
            Os = new()
            {
                Caption = Field(release, "PRETTY_NAME", '=') ?? "Linux",
                Version = Field(release, "VERSION_ID", '='),
                ReleaseId = Field(release, "ID", '='),
                BuildNumber = Read("/proc/sys/kernel/osrelease"),
                OSArchitecture = arch, NativeArchitecture = arch, LocalTimeZone = TimeZoneInfo.Local.Id
            },
            Processor = new()
            {
                Name = Field(cpu, "model name", ':') ?? Field(cpu, "Hardware", ':') ?? arch,
                Speed = double.TryParse(Field(cpu, "cpu MHz", ':'), CultureInfo.InvariantCulture, out var mhz) ? (int)mhz : 0,
                Cores = Environment.ProcessorCount
            }
        };
        if (Directory.Exists(dmi))
            inventory.Bios = new() { SerialNumber = Read(dmi + "product_serial"), Version = Read(dmi + "bios_version") };

        void Section(string name, Action probe)
        {
            ct.ThrowIfCancellationRequested();
            try { probe(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NetworkInformationException or PlatformNotSupportedException)
            { inventory.Warnings.Add(name); }
        }
        Section("Domain", () => inventory.ComputerSystem.Domain = IPGlobalProperties.GetIPGlobalProperties().DomainName);
        Section("CPU topology", () =>
        {
            var cores = Directory.EnumerateDirectories("/sys/devices/system/cpu", "cpu*")
                .Select(p => Read(Path.Combine(p, "topology/thread_siblings_list")))
                .Where(x => !string.IsNullOrEmpty(x)).Distinct().Count();
            if (cores > 0) inventory.Processor.Cores = cores;
        });
        Section("Disks", () => inventory.HardDrives = Directory.EnumerateDirectories("/sys/block")
            .Where(p => !Path.GetFileName(p).StartsWith("loop") && !Path.GetFileName(p).StartsWith("ram"))
            .Select(p => new InventoryHardDrive
            {
                Model = Read(p + "/device/model") ?? Path.GetFileName(p),
                SerialNumber = Read(p + "/device/serial"), FirmwareRevision = Read(p + "/device/rev"),
                SizeMb = long.TryParse(Read(p + "/size"), out var sectors) ? Units(sectors, 2048) : 0
            }).Where(d => d.SizeMb > 0).ToList());
        Section("Volumes", () => inventory.LogicalVolumes = DriveInfo.GetDrives()
            .Where(d => d.DriveType == DriveType.Fixed && d.IsReady && d.TotalSize > 0)
            .Select(d => new InventoryLogicalVolume
            {
                Drive = d.Name, SizeGB = Units(d.TotalSize, 1L << 30), FreeSpaceGB = Units(d.AvailableFreeSpace, 1L << 30),
                FreeSpacePercent = (int)(100.0 * d.AvailableFreeSpace / d.TotalSize)
            }).ToList());
        Section("Network", () => inventory.Nics = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback).Select(n =>
            {
                var ips = n.GetIPProperties();
                return new InventoryNic
                {
                    Name = n.Name, Description = n.Description, Type = n.NetworkInterfaceType.ToString(),
                    Status = n.OperationalStatus.ToString(), Mac = n.GetPhysicalAddress().ToString(),
                    Ips = string.Join(",", ips.UnicastAddresses.Select(a => a.Address)),
                    IpNetworks = string.Join(",", ips.UnicastAddresses.Select(a => $"{a.Address}/{a.PrefixLength}")),
                    Gateways = string.Join(",", ips.GatewayAddresses.Select(g => g.Address))
                };
            }).ToList());
        try
        {
            var deb = File.Exists("/var/lib/dpkg/status") && File.Exists("/usr/bin/dpkg-query");
            var output = deb
                ? await LinuxTools.RunAsync("/usr/bin/dpkg-query", ct, "-W", "-f=${db:Status-Status}\\t${binary:Package}\\t${Version}\\n")
                : await LinuxTools.RunAsync("/usr/bin/rpm", ct, "-qa", "--qf", "installed\\t%{NAME}\\t%{EVR}\\n");
            inventory.Software = ParsePackages(output);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is IOException or InvalidDataException or System.ComponentModel.Win32Exception or OperationCanceledException)
        { inventory.Warnings.Add("Software"); }
        return inventory;
    }

    internal static List<InventorySoftware> ParsePackages(string output)
    {
        var packages = new List<InventorySoftware>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.TrimEnd('\r').Split('\t');
            if (fields.Length != 3) throw new InvalidDataException("Malformed package listing.");
            if (fields[0] != "installed") continue;
            if (fields[1].Length == 0 || fields[2].Length == 0) throw new InvalidDataException("Incomplete package.");
            var numbers = fields[2].Split(':').Last().Split('.', '-', '+', '~')
                .Take(4).Select(x => int.TryParse(x, out var n) ? n : 0).ToArray();
            packages.Add(new() { Name = fields[1], Version = fields[2], Major = numbers[0],
                Minor = numbers.ElementAtOrDefault(1), Build = numbers.ElementAtOrDefault(2), Revision = numbers.ElementAtOrDefault(3) });
        }
        if (packages.Count is 0 or > 20000) throw new InvalidDataException("Unusable package listing.");
        return packages.DistinctBy(p => (p.Name, p.Version)).ToList();
    }
}
