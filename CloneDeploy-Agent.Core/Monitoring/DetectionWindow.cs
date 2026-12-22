using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

// Coalesce matches by second and bound memory even for logs with attacker-controlled identifiers.
internal sealed class DetectionWindow(OccurrenceSettings settings)
{
    internal sealed record Bucket(long At, string Key, int Count);
    private readonly Dictionary<(long At, string Key), int> samples = [];
    private long overflow;

    internal void Begin(long cutoff, IEnumerable<Bucket>? restore = null)
    {
        if (restore != null)
        {
            samples.Clear();
            foreach (var item in restore) samples[(item.At, item.Key)] = item.Count;
        }
        foreach (var key in samples.Keys.Where(k => k.At <= cutoff).ToArray()) samples.Remove(key);
    }

    internal void Add(long at, string? key)
    {
        if (key == null) return;
        if (samples.Count >= 32768 && !samples.ContainsKey((at, key))) { overflow = at; return; }
        samples[(at, key)] = Math.Min(int.MaxValue - 1, samples.GetValueOrDefault((at, key))) + 1;
    }

    internal Bucket[] Snapshot() => samples.Select(p => new Bucket(p.Key.At, p.Key.Key, p.Value)).ToArray();

    internal CheckResult Result(long cutoff)
    {
        var top = samples.GroupBy(s => s.Key.Key).Select(g => new { Key = g.Key, Count = g.Sum(x => (long)x.Value),
            First = g.Min(x => x.Key.At), Last = g.Max(x => x.Key.At) }).OrderByDescending(x => x.Count)
            .ThenBy(x => x.Key, StringComparer.Ordinal).FirstOrDefault();
        if (top == null || top.Count < settings.Count)
        {
            if (overflow > cutoff) throw new InvalidDataException("Detection window limit exceeded.");
            return new(null, "Below detection threshold");
        }
        var source = ((IDetection)settings).GroupBy == DetectionGroup.All ? "" : $" ({((IDetection)settings).GroupBy} {top.Key})";
        return new(settings.Severity, $"{top.Count} matches in {settings.WindowMinutes} min{source}. " +
            $"First {DateTimeOffset.FromUnixTimeSeconds(top.First):u}, last {DateTimeOffset.FromUnixTimeSeconds(top.Last):u}");
    }
}
