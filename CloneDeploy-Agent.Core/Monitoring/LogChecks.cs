using System.Globalization;
using System.Text;
using System.Text.Json;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

// Owned by one scheduler loop. Pattern matching and event payloads stay on the endpoint.
internal sealed class LogChecks : IDisposable
{
    private readonly OccurrenceSettings settings;
    private readonly TimeProvider clock;
    private readonly Func<string, bool>? match;
    private readonly LogFileTail? file;
    private readonly string source;
    private readonly DetectionWindow? window;
    private readonly DetectionMatcher? matcher;
    private string? cursor;
    private SortedDictionary<long, int> journal = [];

    internal LogChecks(string directory, Guid device, AgentMonitor rule, OccurrenceSettings settings, TimeProvider clock)
    {
        this.settings = settings;
        this.clock = clock;
        if (settings is IDetection detection)
        {
            matcher = new(detection);
            window = new(settings);
        }
        if (settings is JournalSettings pattern)
        {
            if (pattern.RegexMatch)
            {
                var regex = pattern.CreateRegex();
                match = regex.IsMatch;
            }
            else match = text => text.Contains(pattern.Pattern, StringComparison.Ordinal);
        }

        if (settings is LogPatternSettings log)
            file = new LogFileTail(directory, device, rule, log, match!, window, matcher);
        source = settings switch
        {
            EventCheckSettings evt => $"{evt.Channel} event {evt.EventId}",
            LogPatternSettings path => Path.GetFileName(path.Path),
            _ => "System journal"
        };
    }

    internal async Task<CheckResult> ReadAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var cutoff = now - settings.WindowMinutes * 60;
        if (settings is SecurityEventSettings security && OperatingSystem.IsWindows())
        {
            window!.Begin(cutoff, []);
            WindowsSecurity.CountEvents(security.Channel, security.EventId, security, ct,
                fields => window.Add(DateTimeOffset.TryParse(fields.GetValueOrDefault("@timestamp"), out var time)
                    ? time.ToUnixTimeSeconds() : now, matcher!.Event(fields)));
            return window.Result(cutoff);
        }
        var count = settings switch
        {
            EventCheckSettings evt when OperatingSystem.IsWindows() =>
                WindowsSecurity.CountEvents(evt.Channel, evt.EventId, evt, ct),
            LogPatternSettings => await file!.CountAsync(now, cutoff, ct),
            JournalSettings when OperatingSystem.IsLinux() => await JournalAsync(cutoff, ct),
            _ => throw new PlatformNotSupportedException()
        };
        if (window != null) return window.Result(cutoff);
        var exceeded = count >= settings.Count;
        var status = exceeded ? $"At least {settings.Count}" : $"{count}";
        return new(exceeded ? settings.Severity : null, $"{status} matches in {settings.WindowMinutes} min ({source})");
    }

    private async Task<int> JournalAsync(long cutoff, CancellationToken ct)
    {
        // Rebuild the window from journal timestamps on restart or after losing a cursor.
        var position = cursor == null ? $"--since=@{cutoff}" : "--after-cursor=" + cursor;
        var command = UnixSecurity.Command("/usr/bin/journalctl", "--quiet", "--no-pager", "--output=json",
            "--output-fields=MESSAGE,SYSLOG_IDENTIFIER", position);
        if (settings is SecurityJournalSettings { Identifier.Length: > 0 } filter)
            command.ArgumentList.Add("SYSLOG_IDENTIFIER=" + filter.Identifier);
        try
        {
            return await ReadJournalAsync(cutoff, consume => UnixSecurity.ExecuteAsync(command, consume, ct));
        }
        catch
        {
            cursor = null;
            throw;
        }
    }

    internal async Task<int> ReadJournalAsync(long cutoff, Func<Action<string>, Task> read)
    {
        window?.Begin(cutoff, cursor == null ? [] : null);
        var next = cursor;
        var counts = cursor == null ? new SortedDictionary<long, int>() : new SortedDictionary<long, int>(journal);
        while (counts.Count != 0 && counts.First().Key <= cutoff) counts.Remove(counts.First().Key);
        await read(line =>
        {
            using var record = JsonDocument.Parse(line);
            var entry = record.RootElement;
            var id = entry.GetProperty("__CURSOR").GetString() ?? throw new InvalidDataException();
            if (id == next) return;
            next = id;
            var at = long.Parse(entry.GetProperty("__REALTIME_TIMESTAMP").GetString()!, CultureInfo.InvariantCulture) / 1000000;
            if (at <= cutoff || !entry.TryGetProperty("MESSAGE", out var message)) return;
            var text = message.ValueKind switch
            {
                JsonValueKind.String => message.GetString(),
                JsonValueKind.Array => Encoding.UTF8.GetString(message.EnumerateArray().Select(x => x.GetByte()).ToArray()),
                _ => null
            };
            if (window != null && text != null) window.Add(at, matcher!.Line(text));
            else if (text != null && match!(text)) counts[at] = Math.Min(settings.Count, counts.GetValueOrDefault(at) + 1);
        });
        // Only the newest threshold-sized set of matches can influence the next sample.
        long total = counts.Values.Sum(x => (long)x);
        while (total > settings.Count)
        {
            var oldest = counts.First();
            if (total - oldest.Value < settings.Count) break;
            total -= oldest.Value;
            counts.Remove(oldest.Key);
        }
        journal = counts;
        cursor = next;
        return (int)Math.Min(settings.Count, total);
    }

    public void Dispose() => file?.Dispose();
}
