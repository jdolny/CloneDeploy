using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

internal static class FlappingDetection
{
    // Called only on an opening, under the same device lock as recovery. The latest
    // incident holds the state even while closed, so a restart cannot reset a flap.
    internal static async Task<bool> OpenAsync(CloneDeployDbContext db, MonitorIncident alert,
        MonitorIncident? previous, CancellationToken ct)
    {
        if (previous == null) return false;
        var settings = await db.Set<MonitoringProtection>().FindAsync([1], ct)
            ?? throw new InvalidOperationException("Missing monitoring protection settings.");
        if (previous.Flapping)
        {
            previous.Flapping = false;
            if (settings.DetectFlapping && previous.ChangedUtc.AddMinutes(settings.StableMinutes) > alert.StartedUtc)
            {
                alert.Flapping = true;
                return false;
            }
            // A late worker tick must not merge two separate cycles.
            if (settings.DetectFlapping) Stabilize(previous, previous.ChangedUtc.AddMinutes(settings.StableMinutes));
            else previous.StabilizedUtc = alert.StartedUtc;
        }
        alert.StabilizedUtc = previous.StabilizedUtc;
        if (!settings.DetectFlapping) return false;
        var start = alert.StartedUtc.AddMinutes(-settings.WindowMinutes);
        if (previous.StabilizedUtc is { } reset && reset > start) start = reset;
        if (previous.StartedUtc < start) return false;

        var prior = await db.Set<MonitorIncident>().Where(a => a.DeviceId == alert.DeviceId &&
            a.MonitorId == alert.MonitorId && a.Revision == alert.Revision && !a.Retired &&
            a.StartedUtc >= start && a.StartedUtc < alert.StartedUtc)
            .Take(settings.Occurrences - 1).CountAsync(ct);
        alert.Flapping = prior >= settings.Occurrences - 1;
        return alert.Flapping;
    }

    private static void Stabilize(MonitorIncident alert, DateTime at)
    {
        alert.Flapping = false;
        alert.StabilizedUtc = at;
        alert.Record(AlertEventKind.Stabilized, at, alert.ClosedUtc.HasValue
            ? "The check has stabilized and is healthy." : "The check has stabilized but the alert is still open.", notify: true);
    }

    internal static async Task SettleAsync(CloneDeployDbContext db, DateTime now, CancellationToken ct)
    {
        var settings = await db.Set<MonitoringProtection>().AsNoTracking().SingleAsync(x => x.Id == 1, ct);
        var cutoff = now.AddMinutes(-settings.StableMinutes);
        var due = await db.Set<MonitorIncident>().Where(a => a.Flapping &&
                (!settings.DetectFlapping || a.ChangedUtc <= cutoff))
            .Select(a => new { a.Id, a.DeviceId }).ToListAsync(ct);
        foreach (var row in due)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await AlertLifecycle.LockAsync(db, row.DeviceId, ct);
            var alert = await db.Set<MonitorIncident>().SingleOrDefaultAsync(a => a.Id == row.Id && a.Flapping, ct);
            if (alert != null)
            {
                if (!settings.DetectFlapping)
                {
                    alert.Flapping = false;
                    alert.StabilizedUtc = now;
                }
                else if (alert.ChangedUtc <= cutoff) Stabilize(alert, now);
                await db.SaveChangesAsync(ct);
            }
            await tx.CommitAsync(ct);
            db.ChangeTracker.Clear();
        }
    }
}
