using System.Globalization;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Linux;

internal sealed class LinuxSessions(UserLoginJournal journal)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    internal Func<CancellationToken, Task<string[]>> Users { get; init; } = ReadUsersAsync;
    internal Func<string> Uptime { get; init; } = () => File.ReadAllText("/proc/uptime");

    private static async Task<string[]> ReadUsersAsync(CancellationToken ct)
    {
        const string tool = "/usr/bin/loginctl";
        var list = await LinuxTools.RunAsync(tool, ct, "list-sessions", "--no-legend", "--no-pager");
        var ids = list.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)[0]).ToArray();
        if (ids.Length == 0) return [];
        if (ids.Length > 1024 || ids.Any(id => !id.All(char.IsAsciiLetterOrDigit)))
            throw new InvalidDataException("Unexpected login session list.");
        var details = await LinuxTools.RunAsync(tool, ct, ["show-session", "--no-pager",
            "--property=Name", "--property=Class", "--property=State", .. ids]);
        return ParseSessions(details, ids.Length);
    }

    internal static string[] ParseSessions(string details, int expected)
    {
        var sessions = details.ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        if (sessions.Length != expected) throw new InvalidDataException("Incomplete login session list.");
        var users = new HashSet<string>(StringComparer.Ordinal);
        foreach (var session in sessions)
        {
            var lines = session.Split('\n');
            string Field(string key) => lines.Single(l => l.StartsWith(key + "=", StringComparison.Ordinal))[(key.Length + 1)..];
            if (Field("Class") is not ("user" or "user-early" or "user-light" or "user-early-light") ||
                Field("State") == "closing") continue;
            var name = Field("Name");
            if (string.IsNullOrWhiteSpace(name) || name.Length > 256 || name.Any(char.IsControl))
                throw new InvalidDataException("Invalid login name.");
            users.Add(name);
        }
        return users.Order(StringComparer.Ordinal).ToArray();
    }

    private async Task<string[]> ProbeAsync(CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        return await Users(timeout.Token);
    }

    internal async Task<bool> SampleAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var users = await ProbeAsync(ct);
            journal.Observe(users, DateTimeOffset.UtcNow);
            return true;
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return false; }
        finally { gate.Release(); }
    }

    internal async Task TrackAsync(CancellationToken ct)
    {
        // The first check-in has already sampled the current users.
        var available = true;
        while (true)
        {
            await Task.Delay(TimeSpan.FromSeconds(available ? 10 : 60), ct);
            var success = await SampleAsync(ct);
            if (available && !success) Console.Error.WriteLine("Login history unavailable. Check systemd-logind.");
            available = success;
        }
    }

    internal async Task<IReadOnlyList<AgentUserLogin>?> PendingAsync(CancellationToken ct)
    {
        await SampleAsync(ct);
        try { return journal.Pending(); }
        catch (Exception ex) { Console.Error.WriteLine($"Login history read failed ({ex.GetType().Name})."); return null; }
    }

    internal void Acknowledge(IReadOnlyList<AgentUserLogin> rows)
    {
        try { journal.Acknowledge(rows); }
        catch (Exception ex) { Console.Error.WriteLine($"Login history acknowledgment failed ({ex.GetType().Name})."); }
    }

    internal async Task<AgentDeviceToolReply> StatusAsync(AgentDeviceToolRequest request, Guid device, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        AgentDeviceToolReply Reply(bool ok, string message) => AgentDeviceToolReply.Result(request.RequestId, ok, message);
        if (request.Operation != AgentDeviceOperation.SystemStatus || device == Guid.Empty || request.DeviceGuid != device ||
            request.RequestId == Guid.Empty || request.ExpiresAtUtc <= now || request.ExpiresAtUtc > now.AddMinutes(2))
            return Reply(false, "Invalid or expired status request.");
        long seconds;
        try
        {
            var value = decimal.Parse(Uptime().Split(' ')[0], CultureInfo.InvariantCulture);
            if (value < 0) throw new InvalidDataException();
            seconds = (long)value;
        }
        catch (Exception) { return Reply(false, "Could not read system uptime."); }
        string[] users = [];
        string? error = null;
        try { users = await ProbeAsync(ct); }
        catch (Exception) when (!ct.IsCancellationRequested) { error = "Could not query logged-in users."; }
        return Reply(true, "") with { SystemStatus = new(now, seconds, users, error) };
    }
}
