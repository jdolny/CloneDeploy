using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

// The delivery worker holds a cluster-wide advisory lock. Load the rolling window
// once for this batch, then include successful sends before processing the next row.
internal sealed class MonitorMailLimit(MonitoringProtection settings)
{
    private readonly Dictionary<string, Queue<DateTime>> _sent = new(StringComparer.OrdinalIgnoreCase);

    internal static async Task<MonitorMailLimit> LoadAsync(CloneDeployDbContext db, long[] ids, DateTime now, CancellationToken ct)
    {
        var settings = await db.Set<MonitoringProtection>().AsNoTracking().SingleAsync(x => x.Id == 1, ct);
        var limit = new MonitorMailLimit(settings);
        if (!settings.LimitEmail) return limit;
        var start = now.AddMinutes(-settings.EmailWindowMinutes);
        var recipients = db.Set<MonitorDelivery>().Where(d => ids.Contains(d.Id)).Select(d => d.Address.ToLower());
        var recent = await db.Set<MonitorEvent>().AsNoTracking().Where(e => e.DeliveryAddress != null &&
                e.AtUtc > start && recipients.Contains(e.DeliveryAddress.ToLower()))
            .OrderBy(e => e.AtUtc).Select(e => new { e.DeliveryAddress, e.AtUtc }).ToListAsync(ct);
        foreach (var e in recent) limit.Count(e.DeliveryAddress!, e.AtUtc);
        return limit;
    }

    internal void Count(string address, DateTime at)
    {
        if (!settings.LimitEmail) return;
        if (!_sent.TryGetValue(address, out var times)) _sent[address] = times = new();
        times.Enqueue(at);
    }

    internal int Remaining(string address, DateTime at)
    {
        if (!settings.LimitEmail) return int.MaxValue;
        if (!_sent.TryGetValue(address, out var times)) return settings.EmailLimit;
        var cutoff = at.AddMinutes(-settings.EmailWindowMinutes);
        while (times.TryPeek(out var first) && first <= cutoff) times.Dequeue();
        return settings.EmailLimit - times.Count;
    }
}
