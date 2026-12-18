using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Xml.Linq;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

internal static class UnixSecurity
{
    private const string MacFirewall = "/usr/libexec/ApplicationFirewall/socketfilterfw";
    private const string Firewalld = "/usr/bin/firewall-cmd";
    private const string Ufw = "/usr/sbin/ufw";
    private const string Nft = "/usr/sbin/nft";

    internal static async Task<string[]> GroupAsync(string name, CancellationToken ct)
    {
        if (OperatingSystem.IsMacOS())
        {
            var plist = await ReadAsync("/usr/bin/dscl", ct, "-plist", ".", "-read", "/Groups/" + name);
            return MacMembers(plist);
        }
        return LinuxMembers(name, await File.ReadAllLinesAsync("/etc/group", ct), await File.ReadAllLinesAsync("/etc/passwd", ct));
    }

    internal static string[] LinuxMembers(string name, IEnumerable<string> groups, IEnumerable<string> users)
    {
        var group = groups.SingleOrDefault(g => g.StartsWith(name + ":", StringComparison.Ordinal))?.Split(':');
        if (group is not { Length: 4 } || !uint.TryParse(group[2], out _)) throw new InvalidDataException("Group unavailable.");
        return group[3].Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Concat(users.Select(u => u.Split(':')).Where(u => u.Length >= 4 && u[3] == group[2]).Select(u => u[0]))
            .Distinct(StringComparer.Ordinal).ToArray();
    }

    internal static string[] MacMembers(string data)
    {
        var dict = XDocument.Parse(data).Root?.Element("dict") ?? throw new InvalidDataException();
        var members = new List<string>();
        foreach (var key in dict.Elements("key"))
        {
            var field = key.Value.Split(':')[^1];
            if (field is not ("GroupMembership" or "GroupMembers" or "NestedGroups")) continue;
            var values = key.ElementsAfterSelf().First();
            if (values.Name != "array") throw new InvalidDataException();
            members.AddRange(values.Elements("string").Select(e => field == "GroupMembership" ? e.Value : $"{field} {e.Value}"));
        }
        return members.ToArray();
    }

    internal static async Task<int> FailuresAsync(OccurrenceSettings settings, CancellationToken ct)
    {
        var count = 0;
        bool mac = OperatingSystem.IsMacOS();
        var minutes = settings.WindowMinutes.ToString(CultureInfo.InvariantCulture);
        var start = mac
            ? Command("/usr/bin/log", "show", "--style", "ndjson", "--last", minutes + "m", "--predicate",
                "(process == 'sshd' OR process == 'sshd-session' OR process == 'loginwindow' OR process == 'opendirectoryd') AND " +
                "(eventMessage CONTAINS[c] 'authentication failed' OR eventMessage CONTAINS[c] 'failed password' OR " +
                "eventMessage CONTAINS[c] 'failed publickey' OR eventMessage CONTAINS[c] 'authentication failure')")
            : Command("/usr/bin/journalctl", "--quiet", "--no-pager", "--reverse", "--output=cat", "--since=-" + minutes + "min",
                "_COMM=sshd", "_COMM=sshd-session", "_COMM=login", "_COMM=gdm-password", "_COMM=su");
        await ExecuteAsync(start, line =>
        {
            if (count >= settings.Count) return;
            if (mac)
            {
                using var item = System.Text.Json.JsonDocument.Parse(line);
                if (item.RootElement.TryGetProperty("eventMessage", out _)) count++;
            }
            else if (LoginFailure(line)) count++;
        }, ct, () => count >= settings.Count);
        return count;
    }

    // OpenSSH can log both a PAM diagnostic and an authentication result for one attempt.
    internal static bool LoginFailure(string line) =>
        line.StartsWith("Failed password for ", StringComparison.Ordinal) ||
        line.StartsWith("Failed publickey for ", StringComparison.Ordinal) ||
        line.StartsWith("Failed keyboard-interactive", StringComparison.Ordinal) ||
        line.StartsWith("FAILED LOGIN ", StringComparison.Ordinal) ||
        line.StartsWith("pam_unix(", StringComparison.Ordinal) &&
        !line.StartsWith("pam_unix(sshd:", StringComparison.Ordinal) &&
        !line.StartsWith("pam_unix(login:", StringComparison.Ordinal) &&
        line.Contains(":auth): authentication failure", StringComparison.Ordinal);

    internal static async Task<string?> DisabledAsync(CancellationToken ct)
    {
        if (OperatingSystem.IsMacOS())
            return MacDisabled(await ReadAsync(MacFirewall, ct, "--getglobalstate")) ? "Application Firewall disabled" : null;
        if (File.Exists(Firewalld))
        {
            var state = (await ReadAsync("/usr/bin/systemctl", ct, "show", "firewalld.service", "--property=ActiveState", "--value")).Trim();
            return state switch
            {
                "active" => null, "inactive" or "failed" => "firewalld inactive",
                _ => throw new InvalidDataException("Unknown firewalld state.")
            };
        }
        if (File.Exists(Ufw)) return UfwDisabled(await ReadAsync(Ufw, ct, "status")) ? "UFW inactive" : null;
        if (File.Exists(Nft))
        {
            var rules = await ReadAsync(Nft, ct, "--stateless", "list", "ruleset");
            return rules.Contains("hook input ", StringComparison.Ordinal) ? null : "No nftables input chain";
        }
        throw new NotSupportedException("No supported firewall.");
    }

    internal static bool MacDisabled(string text) =>
        text.Contains("State = 0", StringComparison.OrdinalIgnoreCase) ? true :
        text.Contains("State = 1", StringComparison.OrdinalIgnoreCase) || text.Contains("State = 2", StringComparison.OrdinalIgnoreCase)
            ? false : throw new InvalidDataException("Unknown Application Firewall state.");

    internal static bool UfwDisabled(string text) => text.TrimStart().Split('\n')[0].Trim() switch
    {
        "Status: active" => false, "Status: inactive" => true, _ => throw new InvalidDataException("Unknown UFW status.")
    };

    internal static async Task<string[]> RulesAsync(CancellationToken ct)
    {
        if (OperatingSystem.IsMacOS())
            return [await ReadAsync(MacFirewall, ct, "--listapps"), await ReadAsync(MacFirewall, ct, "--getblockall"),
                await ReadAsync(MacFirewall, ct, "--getallowsigned"), await ReadAsync(MacFirewall, ct, "--getstealthmode")];
        if (File.Exists(Firewalld))
        {
            var zones = await ReadAsync(Firewalld, ct, "--list-all-zones");
            var help = await ReadAsync(Firewalld, ct, "--help");
            return help.Contains("--list-all-policies", StringComparison.Ordinal)
                ? [zones, await ReadAsync(Firewalld, ct, "--list-all-policies")] : [zones];
        }
        if (File.Exists(Ufw))
        {
            var status = await ReadAsync(Ufw, ct, "status", "verbose");
            if (UfwDisabled(status)) throw new InvalidOperationException("UFW inactive.");
            return [status];
        }
        if (File.Exists(Nft)) return [await ReadAsync(Nft, ct, "--stateless", "list", "ruleset")];
        throw new NotSupportedException("No supported firewall.");
    }

    internal static ProcessStartInfo Command(string executable, params string[] args)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            RedirectStandardInput = true
        };
        start.Environment["LC_ALL"] = "C";
        foreach (var arg in args) start.ArgumentList.Add(arg);
        return start;
    }

    private static async Task<string> ReadAsync(string exe, CancellationToken ct, params string[] args)
    {
        var text = new StringBuilder();
        await ExecuteAsync(Command(exe, args), line =>
        {
            if (text.Length + line.Length > 4 * 1024 * 1024) throw new InvalidDataException("Security snapshot too large.");
            text.AppendLine(line);
        }, ct);
        if (text.Length == 0 && exe != Nft) throw new InvalidDataException("Empty security snapshot.");
        return text.ToString();
    }

    internal static async Task ExecuteAsync(ProcessStartInfo start, Action<string> consume, CancellationToken ct, Func<bool>? complete = null)
    {
        ct.ThrowIfCancellationRequested();
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        try
        {
            process.StandardInput.Close();
            var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, ct);
            while (await process.StandardOutput.ReadLineAsync(ct) is { } line)
            {
                if (line.Length > 0) consume(line);
                if (complete?.Invoke() == true)
                {
                    // The threshold is already met. Stop reading the remainder of a busy audit log.
                    if (!process.HasExited)
                    {
                        try { process.Kill(); }
                        catch (InvalidOperationException) when (process.HasExited) { }
                    }
                    await Task.WhenAll(process.WaitForExitAsync(ct), errors);
                    return;
                }
            }
            await Task.WhenAll(process.WaitForExitAsync(ct), errors);
            if (process.ExitCode != 0) throw new InvalidOperationException("Security query failed.");
        }
        catch
        {
            try { process.Kill(true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            throw;
        }
    }
}
