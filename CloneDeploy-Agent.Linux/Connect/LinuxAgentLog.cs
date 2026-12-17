using System.Text;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Linux;

internal sealed class LinuxAgentLog
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<Guid, (byte[] Bytes, DateTimeOffset Expires)> snapshots = [];

    internal Func<bool, CancellationToken, Task<string>> ReadJournal { get; init; } = (download, ct) =>
        LinuxTools.RunAsync("/usr/bin/journalctl", ct, "--no-pager", "--quiet", "--utc", "--output=short-iso",
            download ? "--lines=10000" : "--lines=250", "_SYSTEMD_UNIT=clonedeploy-agent.service");

    internal async Task<AgentLogReply> ReadAsync(AgentLogRequest request, Guid device, CancellationToken ct)
    {
        AgentLogReply Fail(string message) => new(request.RequestId, false, "", message);
        var now = DateTimeOffset.UtcNow;
        if (device == Guid.Empty || request.RequestId == Guid.Empty || request.DeviceGuid != device ||
            request.ExpiresAtUtc <= now || request.ExpiresAtUtc > now.AddMinutes(1) ||
            request.DownloadId == Guid.Empty || request.Offset < 0)
            return Fail("Invalid or expired log request.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(request.ExpiresAtUtc - now);
        if (!await gate.WaitAsync(0, ct)) return Fail("Another log read is in progress.");
        try
        {
            foreach (var key in snapshots.Where(x => x.Value.Expires <= now).Select(x => x.Key).ToArray())
                snapshots.Remove(key);
            if (request.DownloadId is not { } id)
            {
                var text = await ReadJournal(false, timeout.Token);
                if (text.Length > AgentLogReply.MaxCharacters)
                {
                    text = text[^AgentLogReply.MaxCharacters..];
                    if (char.IsLowSurrogate(text[0])) text = text[1..];
                }
                return new(request.RequestId, true, text, "Latest Linux agent journal entries.");
            }
            if (request.Offset == 0 && !snapshots.ContainsKey(id))
            {
                if (snapshots.Count >= 4) return Fail("Too many active log downloads.");
                var data = Encoding.UTF8.GetBytes(await ReadJournal(true, timeout.Token));
                if (data.Length > AgentLogReply.MaxDownloadBytes) return Fail("The journal exceeds the log download limit.");
                snapshots.Add(id, (data, now.AddMinutes(2)));
            }
            if (!snapshots.TryGetValue(id, out var snapshot) || request.Offset > snapshot.Bytes.Length)
                return Fail("Invalid or expired log download.");
            var length = Math.Min(AgentLogReply.ChunkBytes, snapshot.Bytes.Length - request.Offset);
            var chunk = snapshot.Bytes.AsSpan(request.Offset, length).ToArray();
            if (request.Offset + length == snapshot.Bytes.Length) snapshots.Remove(id);
            return new(request.RequestId, true, "", "Linux agent journal.") { Data = chunk, TotalBytes = snapshot.Bytes.Length };
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return Fail("Could not read the Linux agent journal."); }
        finally { gate.Release(); }
    }
}
