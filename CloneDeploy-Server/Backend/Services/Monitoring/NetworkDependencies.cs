using System.Security.Claims;
using System.Text.Json;
using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Common;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public sealed record ParentCheck(int ParentId, int MonitorId, string Name, string Monitor);
public sealed record DependencySettings(List<ParentCheck> Parents, List<ParentCheck> Choices, bool Unreachable);
internal sealed record DependencyState(HashSet<int> Blocked, HashSet<int> Waiting, HashSet<int> Initial);

internal static class NetworkDependencies
{
    internal static readonly MonitorType[] Availability =
        [MonitorType.Ping, MonitorType.TcpPort, MonitorType.Http, MonitorType.Internet, MonitorType.SnmpSystem];

    internal static bool IsAvailability(MonitorType type) => Availability.Contains(type);

    internal static IQueryable<ParentCheck> Options(CloneDeployDbContext db, int subject) =>
        (from a in NetworkAssignments.Targets(db)
         join m in db.Set<MonitorDefinition>() on a.MonitorId equals m.Id
         where a.DeviceId != subject && Availability.Contains(m.Type) &&
            (!m.AutomaticSnmp || db.Set<NetworkTarget>().Any(n => n.Id == -a.DeviceId && n.AvailabilityCheckId == DeviceAvailability.SnmpOnly))
         orderby a.DeviceName, m.Name
         select new ParentCheck(-a.DeviceId, m.Id, a.DeviceName, m.Name));

    internal static bool HasCycle(List<NetworkDependency> links, int target, IEnumerable<int> parents)
    {
        var upstream = links.Where(x => x.TargetId.HasValue).ToLookup(x => x.TargetId!.Value, x => x.ParentId);
        var pending = new Stack<int>(parents);
        var seen = new HashSet<int>();
        while (pending.TryPop(out var id))
        {
            if (id == target) return true;
            if (seen.Add(id)) foreach (var parent in upstream[id]) pending.Push(parent);
        }
        return false;
    }

    // Negative subjects are network targets, positive subjects are managed devices.
    internal static async Task<DependencyState> ReadAsync(CloneDeployDbContext db, DateTime now, CancellationToken ct,
        List<NetworkDependency>? links = null)
    {
        links ??= await db.Set<NetworkDependency>().AsNoTracking().ToListAsync(ct);
        if (links.Count == 0) return new([], [], []);
        var unavailable = NetworkAssignments.Unavailable(db, now);
        var samples = await (from s in db.Set<NetworkCheckState>()
            join n in db.Set<NetworkTarget>() on s.TargetId equals n.Id
            join m in db.Set<MonitorDefinition>() on s.MonitorId equals m.Id
            where db.Set<NetworkDependency>().Any(d => d.ParentId == n.Id && d.MonitorId == m.Id) &&
                n.CheckRevision == s.TargetRevision && s.MonitorRevision == m.Revision && Availability.Contains(m.Type) &&
                !unavailable.Contains(-n.Id) && NetworkAssignments.Targets(db).Any(a => a.DeviceId == -n.Id && a.MonitorId == m.Id)
            select new { s.TargetId, s.MonitorId, s.Healthy, s.CheckedUtc, s.NextUtc, s.Lease, m.SampleSeconds, n.AvailabilityCheckId, m.Type, s.Detail })
            .ToDictionaryAsync(s => (s.TargetId, s.MonitorId), ct);

        var remaining = links.GroupBy(l => l.DeviceId ?? -l.TargetId!.Value).ToDictionary(g => g.Key, g => g.Count());
        var children = links.ToLookup(l => -l.ParentId);
        var failed = new HashSet<int>();
        var blocked = new HashSet<int>();
        var pending = new List<NetworkDependency>();
        var queue = new Queue<int>();
        void Mark(NetworkDependency link)
        {
            var child = link.DeviceId ?? -link.TargetId!.Value;
            if (failed.Add(link.Id) && --remaining[child] == 0 && blocked.Add(child)) queue.Enqueue(child);
        }
        foreach (var link in links)
        {
            if (!samples.TryGetValue((link.ParentId, link.MonitorId), out var s)) continue;
            if (s.Healthy == false && !DeviceAvailability.IsPingThreshold(s.AvailabilityCheckId, s.Type, s.Detail) && s.CheckedUtc >= now.AddSeconds(-2 * s.SampleSeconds - 30)) Mark(link);
            // Give a due parent a chance to finish before starting its children.
            if (s.NextUtc <= now || s.Lease != Guid.Empty)
                pending.Add(link);
        }
        while (queue.TryDequeue(out var parent))
            foreach (var child in children[parent]) Mark(child);
        // A paused parent cannot be polled. Do not delay children that have a redundant path.
        var waiting = pending.Where(l => !blocked.Contains(-l.ParentId))
            .Select(l => l.DeviceId ?? -l.TargetId!.Value).ToHashSet();
        var initial = pending.Where(l => !blocked.Contains(-l.ParentId) && samples[(l.ParentId, l.MonitorId)].CheckedUtc == null)
            .Select(l => l.DeviceId ?? -l.TargetId!.Value).ToHashSet();
        return new(blocked, waiting, initial);
    }
}

public sealed partial class MonitoringAdministration
{
    public Task<ServiceResult<DependencySettings>> DependenciesAsync(int subject) => ServiceOperations.RunAsync(async () =>
    {
        if (!await ViewAsync() || subject >= 0 && !await access.AllowedAsync(Constants.Permissions.DeviceView))
            return ServiceResult<DependencySettings>.Fail(Forbidden);
        await using var db = await factory.CreateContextAsync();
        var parents = await (from l in db.Set<NetworkDependency>()
            join n in db.Set<NetworkTarget>() on l.ParentId equals n.Id
            join m in db.Set<MonitorDefinition>() on l.MonitorId equals m.Id
            where l.TargetId == -subject || l.DeviceId == subject
            orderby n.Name
            select new ParentCheck(n.Id, m.Id, n.Name, m.Name)).ToListAsync();
        var choices = await CanEditAsync() ? (await NetworkDependencies.Options(db, subject).ToListAsync()).Distinct().ToList() : [];
        var down = parents.Count != 0 && (await NetworkDependencies.ReadAsync(db, DateTime.UtcNow, default)).Blocked.Contains(subject);
        return ServiceResult<DependencySettings>.Ok(new(parents, choices, down));
    }, logger);

    public Task<ServiceResult> SaveDependenciesAsync(int subject, List<ParentCheck> original, List<ParentCheck> selected) =>
        ServiceOperations.RunAsync(async () =>
    {
        if (!await CanEditAsync() || subject >= 0 && !await access.AllowedAsync(Constants.Permissions.DeviceView))
            return ServiceResult.Fail(Forbidden);
        if (subject is 0 or int.MinValue || selected.DistinctBy(x => x.ParentId).Count() != selected.Count)
            return ServiceResult.Fail("Monitoring.InvalidParents");
        await using var db = await factory.CreateContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        // Serialize topology edits so concurrent changes cannot introduce a cycle.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(68335, 1)");
        var name = subject < 0 ? await db.Set<NetworkTarget>().Where(t => t.Id == -subject).Select(t => t.Name).SingleOrDefaultAsync()
            : await DeviceGroupMembershipQuery.AllDevices(db).Where(d => d.Id == subject).Select(d => d.Name).SingleOrDefaultAsync();
        if (name == null) return ServiceResult.Fail(Conflict);
        var links = await db.Set<NetworkDependency>().ToListAsync();
        var existing = links.Where(l => l.TargetId == -subject || l.DeviceId == subject).ToArray();
        var before = existing.Select(x => (x.ParentId, x.MonitorId)).ToHashSet();
        if (!before.SetEquals(original.Select(x => (x.ParentId, x.MonitorId)))) return ServiceResult.Fail(Conflict);
        var valid = (await NetworkDependencies.Options(db, subject).ToListAsync()).Select(x => (x.ParentId, x.MonitorId)).ToHashSet();
        if (selected.Any(x => !valid.Contains((x.ParentId, x.MonitorId))) ||
            subject < 0 && NetworkDependencies.HasCycle(links, -subject, selected.Select(p => p.ParentId)))
            return ServiceResult.Fail("Monitoring.InvalidParents");
        foreach (var link in existing)
        {
            var match = selected.SingleOrDefault(p => p.ParentId == link.ParentId);
            if (match == null) db.Remove(link);
            else link.MonitorId = match.MonitorId;
        }
        foreach (var p in selected.Where(p => existing.All(x => x.ParentId != p.ParentId)))
            db.Add(new NetworkDependency { ParentId = p.ParentId, MonitorId = p.MonitorId,
                DeviceId = subject > 0 ? subject : null, TargetId = subject < 0 ? -subject : null });
        var user = await access.CurrentUserAsync();
        db.AuditLogs.Add(new AuditLog { AppUserId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!),
            UserName = user.Identity?.Name ?? "", ObjectType = nameof(NetworkDependency), ObjectId = Math.Abs(subject),
            ObjectName = name, AuditType = AuditType.Update,
            ObjectJson = JsonSerializer.Serialize(new { subject, parents = selected.Select(x => new { x.ParentId, x.MonitorId }) }) });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Ok();
    }, logger, mapError: MapError);
}
