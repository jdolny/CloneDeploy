using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

internal readonly record struct LinkCounters(long Received, long Sent, long Speed);
internal sealed record LinuxLoad(double One, double Five, double Fifteen, int Processors)
{
    internal static LinuxLoad Parse(string line, int processors)
    {
        var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < 3 || processors < 1) throw new InvalidDataException("Invalid Linux load average.");
        double Read(int i) => double.TryParse(fields[i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
            out var value) && double.IsFinite(value) && value >= 0 ? value : throw new InvalidDataException("Invalid Linux load average.");
        return new(Read(0), Read(1), Read(2), processors);
    }

    internal double Measure(LoadAverageSettings settings)
    {
        var value = settings.Minutes switch { 1 => One, 5 => Five, 15 => Fifteen, _ => throw new InvalidDataException() };
        return settings.Normalize ? value * 100 / Processors : value;
    }
}

internal sealed record PerformanceSample(double? Value = null, ulong Total = 0, ulong Idle = 0,
    Dictionary<string, LinkCounters>? Links = null, LinuxLoad? Load = null)
{
    public double? PercentSince(PerformanceSample? before, TimeSpan elapsed)
    {
        if (Value.HasValue) return Value;
        if (before == null || elapsed <= TimeSpan.Zero) return null;
        if (Links == null)
        {
            if (Total <= before.Total || Idle < before.Idle || Idle - before.Idle > Total - before.Total) return null;
            return 100d * (1 - (double)(Idle - before.Idle) / (Total - before.Total));
        }

        double? busiest = null;
        foreach (var (id, link) in Links)
        {
            if (before.Links == null || !before.Links.TryGetValue(id, out var old) || link.Speed <= 0 ||
                link.Speed != old.Speed || link.Received < old.Received || link.Sent < old.Sent) continue;
            // Full-duplex links can transmit and receive simultaneously.
            var bytes = Math.Max(link.Received - old.Received, link.Sent - old.Sent);
            busiest = Math.Max(busiest ?? 0, Math.Min(100, bytes * 800d / elapsed.TotalSeconds / link.Speed));
        }
        return busiest;
    }
}

internal static class PerformanceSource
{
    internal static PerformanceSample Read(MonitorType type) => type switch
    {
        MonitorType.CpuUsage => Cpu(),
        // Load is host-wide. Count online CPUs even when the agent runs with a CPU quota.
        MonitorType.LoadAverage when OperatingSystem.IsLinux() => new(Load: LinuxLoad.Parse(
            File.ReadAllText("/proc/loadavg"), File.ReadLines("/proc/stat").Skip(1)
                .TakeWhile(line => line.StartsWith("cpu", StringComparison.Ordinal)).Count())),
        MonitorType.MemoryUsage => Memory(),
        MonitorType.DiskUsage => Disk(),
        MonitorType.NetworkUsage => Network(),
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    private static PerformanceSample Cpu()
    {
        if (OperatingSystem.IsWindows())
        {
            if (!GetSystemTimes(out var idle, out var kernel, out var user)) throw new IOException("GetSystemTimes");
            return new(Total: kernel + user, Idle: idle);
        }
        if (OperatingSystem.IsMacOS())
        {
            var ticks = HostStatistics(3, 4); // HOST_CPU_LOAD_INFO: user, system, idle, nice.
            return new(Total: (ulong)ticks[0] + ticks[1] + ticks[2] + ticks[3], Idle: ticks[2]);
        }
        return LinuxCpu(File.ReadLines("/proc/stat").First());
    }

    internal static PerformanceSample LinuxCpu(string line)
    {
        var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < 5 || fields[0] != "cpu") throw new InvalidDataException();
        // guest and guest_nice are already counted in user and nice.
        ulong total = 0, idle = 0;
        for (var i = 1; i < Math.Min(fields.Length, 9); i++)
        {
            var ticks = ulong.Parse(fields[i], CultureInfo.InvariantCulture);
            total += ticks;
            if (i is 4 or 5) idle += ticks;
        }
        return new(Total: total, Idle: idle);
    }

    private static PerformanceSample Used(ulong total, ulong available) =>
        total > 0 && available <= total ? new(100d * (total - available) / total) : throw new InvalidDataException();

    private static PerformanceSample Memory()
    {
        if (OperatingSystem.IsWindows())
        {
            var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
            if (!GlobalMemoryStatusEx(ref status)) throw new IOException("GlobalMemoryStatusEx");
            return Used(status.TotalPhysical, status.AvailablePhysical);
        }
        if (OperatingSystem.IsMacOS())
        {
            var pages = HostStatistics(2, 15); // HOST_VM_INFO: free and inactive pages are reclaimable.
            nuint length = sizeof(ulong);
            if (sysctlbyname("hw.memsize", out var total, ref length, IntPtr.Zero, 0) != 0) throw new IOException("hw.memsize");
            return Used(total, ((ulong)pages[0] + pages[2]) * (ulong)Environment.SystemPageSize);
        }
        return LinuxMemory(File.ReadLines("/proc/meminfo"));
    }

    internal static PerformanceSample LinuxMemory(IEnumerable<string> lines)
    {
        ulong? total = null, available = null;
        foreach (var line in lines)
        {
            if (line.StartsWith("MemTotal:", StringComparison.Ordinal)) total = Kilobytes(line);
            if (line.StartsWith("MemAvailable:", StringComparison.Ordinal)) available = Kilobytes(line);
            if (total.HasValue && available.HasValue) return Used(total.Value, available.Value);
        }
        throw new InvalidDataException("Missing memory counters.");
        static ulong Kilobytes(string line) => ulong.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1],
            CultureInfo.InvariantCulture);
    }

    private static PerformanceSample Disk()
    {
        var path = OperatingSystem.IsWindows() ? Path.GetPathRoot(Environment.SystemDirectory)! :
            OperatingSystem.IsMacOS() && Directory.Exists("/System/Volumes/Data") ? "/System/Volumes/Data" : "/";
        var drive = new DriveInfo(path);
        return Used((ulong)drive.TotalSize, (ulong)drive.AvailableFreeSpace);
    }

    private static PerformanceSample Network()
    {
        var links = new Dictionary<string, LinkCounters>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            try
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel ||
                    nic.Speed <= 0) continue;
                var stats = nic.GetIPStatistics();
                links[nic.Id] = new(stats.BytesReceived, stats.BytesSent, nic.Speed);
            }
            catch (Exception ex) when (ex is NetworkInformationException or NotSupportedException or IOException)
            { /* A disappearing adapter must not hide measurements from other adapters. */ }
        }
        return new(Links: links);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, Extended;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    private const string LibSystem = "/usr/lib/libSystem.B.dylib";
    private static readonly Lazy<uint> Host = new(mach_host_self);
    [DllImport(LibSystem)] private static extern uint mach_host_self();
    [DllImport(LibSystem)] private static extern int host_statistics(uint host, int flavor, [Out] uint[] data, ref uint count);
    [DllImport(LibSystem)] private static extern int sysctlbyname(string name, out ulong data, ref nuint size, IntPtr value, nuint length);

    private static uint[] HostStatistics(int flavor, uint count)
    {
        var data = new uint[count];
        if (host_statistics(Host.Value, flavor, data, ref count) != 0 || count < 4) throw new IOException("host_statistics");
        return data;
    }
}
