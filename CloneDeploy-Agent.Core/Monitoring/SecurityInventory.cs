using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

// Persist stable names and fingerprints. Never send command lines, key contents or script bodies.
internal static class SecurityInventory
{
    private static string Entry(string name, string fingerprint, string summary = "")
    {
        if (name.Length > 1024 || name.Any(char.IsControl) || summary.Any(char.IsControl)) throw new InvalidDataException();
        return name + "\t" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprint))) + "\t" + summary;
    }

    private static byte[] Content(string path)
    {
        using var handle = LogFileTail.Open(path);
        _ = LogFileTail.Identity(handle);
        var length = RandomAccess.GetLength(handle);
        if (length > 4194304) throw new InvalidDataException();
        var bytes = new byte[(int)length];
        if (RandomAccess.Read(handle, bytes, 0) != length) throw new EndOfStreamException();
        return bytes;
    }

    internal static string TaskSummary(byte[] bytes)
    {
        try
        {
            using var input = new MemoryStream(bytes);
            using var reader = System.Xml.XmlReader.Create(input, new() { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null });
            var task = XElement.Load(reader);
            string? First(string key) => task.Descendants().FirstOrDefault(e => e.Name.LocalName == key)?.Value;
            var trigger = task.Elements().FirstOrDefault(e => e.Name.LocalName == "Triggers")?.Elements().FirstOrDefault()?.Name.LocalName;
            var exe = Executable(First("Command"));
            var account = First("UserId") ?? First("GroupId") ?? "default";
            return $"program={exe}, run as={account}, trigger={trigger ?? "manual"}";
        }
        catch (System.Xml.XmlException) { return ""; }
    }

    private static string Executable(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return "unknown";
        var path = command.TrimStart();
        var end = path.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (end < 0) return "other";
        return Path.GetFileName(path[..(end + 4)]);
    }

    internal static async Task<string[]> CollectAsync(MonitorType type, CancellationToken ct)
    {
        var entries = new List<string>();
        void FileEntry(string path)
        {
            ct.ThrowIfCancellationRequested();
            if (entries.Count >= 20000) throw new InvalidDataException();
            var info = new FileInfo(path);
            if (info.LinkTarget is { } link)
                entries.Add(Entry(path, link, "symbolic link"));
            else
            {
                var bytes = Content(path);
                var summary = OperatingSystem.IsWindows() && type == MonitorType.TasksChanged ? TaskSummary(bytes) : "";
                entries.Add(Entry(path, Convert.ToHexString(SHA256.HashData(bytes)), summary));
            }
        }
        void Folder(string path, string pattern = "*", bool recurse = false)
        {
            if (!Directory.Exists(path)) return;
            if (new DirectoryInfo(path).LinkTarget != null) throw new InvalidDataException();
            foreach (var item in Directory.EnumerateFiles(path, pattern)) FileEntry(item);
            if (!recurse) return;
            foreach (var child in Directory.EnumerateDirectories(path))
                if (new DirectoryInfo(child).LinkTarget == null) Folder(child, pattern, true);
        }
        void Optional(string path) { if (File.Exists(path)) FileEntry(path); }
        if (OperatingSystem.IsWindows())
        {
            switch (type)
            {
                case MonitorType.ServicesChanged:
                    using (var services = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services") ?? throw new InvalidDataException())
                    foreach (var name in services.GetSubKeyNames())
                    {
                        ct.ThrowIfCancellationRequested();
                        using var service = services.OpenSubKey(name) ?? throw new InvalidDataException();
                        if (service.GetValue("Type") is not int kind || (kind & 0x30) == 0) continue;
                        using var parameters = service.OpenSubKey("Parameters");
                        var start = service.GetValue("Start");
                        var account = service.GetValue("ObjectName");
                        var summary = $"program={Executable(service.GetValue("ImagePath") as string)}, start={start}, account={account}";
                        entries.Add(Entry(name, $"{kind}|{summary}|{service.GetValue("ImagePath")}|{parameters?.GetValue("ServiceDll")}|{service.GetValue("DelayedAutoStart")}", summary));
                    }
                    break;
                case MonitorType.StartupChanged:
                    Startup(Registry.LocalMachine, "Machine", entries);
                    foreach (var sid in Registry.Users.GetSubKeyNames().Where(s => s.StartsWith("S-1-") && !s.EndsWith("_Classes")))
                    {
                        using var user = Registry.Users.OpenSubKey(sid);
                        if (user != null) Startup(user, sid, entries);
                    }
                    Folder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup));
                    using (var profiles = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList"))
                    foreach (var sid in profiles?.GetSubKeyNames() ?? [])
                    {
                        using var profile = profiles!.OpenSubKey(sid);
                        if (profile?.GetValue("ProfileImagePath") is string path && Path.IsPathFullyQualified(path) &&
                            !path.StartsWith(@"\\", StringComparison.Ordinal))
                            Folder(Path.Combine(path, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup"));
                    }
                    break;
                case MonitorType.TasksChanged:
                    Folder(Path.Combine(Environment.SystemDirectory, "Tasks"), "*", true);
                    break;
                case MonitorType.AccountsChanged:
                    foreach (var line in await WindowsQuery("Get-LocalUser | ForEach-Object { $_.SID.Value + ' ' + $_.Enabled + ' ' + $_.Name }", ct))
                    {
                        var fields = line.Split(' ', 3);
                        entries.Add(Entry(fields[0], line, fields[2] + " enabled=" + fields[1]));
                    }
                    break;
                case MonitorType.HostsChanged:
                    Optional(Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts"));
                    break;
                default: throw new InvalidDataException();
            }
        }
        else if (OperatingSystem.IsLinux())
        {
            switch (type)
            {
                case MonitorType.ServicesChanged:
                case MonitorType.TasksChanged:
                case MonitorType.StartupChanged:
                    var suffix = type == MonitorType.TasksChanged ? ".timer" : ".service";
                    var command = UnixSecurity.Command("/usr/bin/systemctl", "list-unit-files", "--no-legend", "--no-pager", "--type=" + suffix[1..]);
                    await UnixSecurity.ExecuteAsync(command, line =>
                    {
                        var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        if (fields.Length < 2 || !fields[0].EndsWith(suffix, StringComparison.Ordinal)) return;
                        if (type == MonitorType.StartupChanged && fields[1] is not ("enabled" or "enabled-runtime")) return;
                        entries.Add(Entry(fields[0], fields[1], fields[1]));
                    }, ct);
                    if (type == MonitorType.StartupChanged)
                    {
                        Optional("/etc/rc.local");
                        Folder("/etc/xdg/autostart", "*.desktop");
                        Folder("/etc/profile.d", "*.sh");
                    }
                    else
                    {
                        foreach (var root in new[] { "/etc/systemd/system", "/usr/lib/systemd/system", "/run/systemd/system" })
                        {
                            Folder(root, "*" + suffix);
                            if (Directory.Exists(root))
                                foreach (var drop in Directory.EnumerateDirectories(root, "*" + suffix + ".d")) Folder(drop, "*.conf");
                        }
                    }
                    if (type == MonitorType.TasksChanged)
                    {
                        Optional("/etc/crontab");
                        foreach (var dir in new[] { "d", "hourly", "daily", "weekly", "monthly" }) Folder("/etc/cron." + dir);
                        Folder("/var/spool/cron", "*", true);
                    }
                    break;
                case MonitorType.AccountsChanged:
                case MonitorType.AuthorizedKeysChanged:
                    foreach (var line in File.ReadLines("/etc/passwd"))
                    {
                        var fields = line.Split(':');
                        if (fields.Length < 7) throw new InvalidDataException();
                        if (type == MonitorType.AccountsChanged)
                        {
                            var summary = $"uid={fields[2]}, gid={fields[3]}, shell={fields[6]}";
                            entries.Add(Entry(fields[0], summary + fields[5], summary));
                        }
                        else if (fields[5].StartsWith('/') && Directory.Exists(fields[5]) && new DirectoryInfo(fields[5]).LinkTarget == null)
                        {
                            var ssh = Path.Combine(fields[5], ".ssh");
                            if (Directory.Exists(ssh) && new DirectoryInfo(ssh).LinkTarget == null)
                                Optional(Path.Combine(ssh, "authorized_keys"));
                        }
                    }
                    break;
                case MonitorType.SudoersChanged:
                    Optional("/etc/sudoers");
                    Folder("/etc/sudoers.d");
                    break;
                case MonitorType.HostsChanged:
                    Optional("/etc/hosts");
                    break;
                default: throw new InvalidDataException();
            }
        }
        else throw new PlatformNotSupportedException();
        return entries.Distinct(StringComparer.Ordinal).ToArray();
    }

    [SupportedOSPlatform("windows")]
    private static void Startup(RegistryKey root, string owner, List<string> entries)
    {
        foreach (var prefix in new[] { @"Software\", @"Software\Wow6432Node\" })
        foreach (var kind in new[] { "Run", "RunOnce" })
        {
            var path = prefix + @"Microsoft\Windows\CurrentVersion\" + kind;
            using var key = root.OpenSubKey(path);
            if (key == null) continue;
            foreach (var name in key.GetValueNames())
            {
                var value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString() ?? "";
                entries.Add(Entry(owner + "\\" + path + "\\" + name, value, "program=" + Executable(value)));
            }
        }
    }

    private static async Task<string[]> WindowsQuery(string query, CancellationToken ct)
    {
        var exe = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var cmd = UnixSecurity.Command(exe, "-NoLogo", "-NoProfile", "-NonInteractive", "-Command",
            "$ErrorActionPreference='Stop'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; " + query);
        cmd.StandardOutputEncoding = Encoding.UTF8;
        var result = new List<string>();
        await UnixSecurity.ExecuteAsync(cmd, result.Add, ct);
        return result.Count > 0 ? result.ToArray() : throw new InvalidDataException();
    }

    internal static async Task<CheckResult> DefenderAsync(ConditionSettings settings, CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var state = (await WindowsQuery("$s=Get-MpComputerStatus; $s.AntivirusEnabled -and $s.RealTimeProtectionEnabled", ct)).Single();
        return bool.Parse(state) ? new(null, "Defender protection enabled") : new(settings.Severity, "Defender antivirus or real-time protection disabled");
    }
}
