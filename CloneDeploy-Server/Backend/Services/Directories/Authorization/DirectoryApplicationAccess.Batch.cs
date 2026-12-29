using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Services;

public static partial class DirectoryApplicationAccess
{
    private sealed record Member(int Source, Guid Id, string? Sid, bool Disabled);

    // No dictionary entry means local. An empty entry means directory-managed but denied,
    // including malformed logins and ambiguous or disabled linked identities.
    internal static async Task<Dictionary<int, HashSet<int>>> MappedGroupsAsync(CloneDeployDbContext db, int[] userIds)
    {
        var logins = await db.UserLogins.Where(x => userIds.Contains(x.UserId) &&
                (x.LoginProvider == "Entra" || x.LoginProvider == "ActiveDirectory"))
            .Select(x => new { x.UserId, x.LoginProvider, x.ProviderKey }).ToListAsync();
        var result = logins.Select(x => x.UserId).Distinct().ToDictionary(id => id, _ => new HashSet<int>());
        if (logins.Count == 0) return result;

        var tenants = (await db.EntraConnections.Select(x => x.TenantId).ToListAsync()).ToHashSet();
        var sources = await db.DirectorySources.Where(x => x.IsEnabled && x.SyncState != null)
            .Select(x => new { x.Id, x.Provider, x.SyncState.RootObjectGuid, x.SyncState.LastSuccessfulSyncAtUtc })
            .ToDictionaryAsync(x => x.Id);
        var ad = sources.Values.Where(x => x.Provider == DirectoryProvider.ActiveDirectory).Select(x => x.Id).ToHashSet();
        var cloud = sources.Values.Where(x => x.Provider == DirectoryProvider.EntraId && tenants.Contains(x.RootObjectGuid))
            .Select(x => x.Id).ToHashSet();
        var keys = logins.Select(x => (x.UserId, Cloud: x.LoginProvider == "Entra", Parts: x.ProviderKey.Split('/')))
            .Where(x => x.Parts.Length == 2 && Guid.TryParse(x.Parts[1], out _))
            .Select(x => (x.UserId, x.Cloud, Source: x.Parts[0], Id: Guid.Parse(x.Parts[1]))).ToArray();
        var ids = keys.Select(x => x.Id).Distinct().ToArray();
        var sourceIds = sources.Keys.ToArray();
        var users = db.DirectoryObjects.Where(x => sourceIds.Contains(x.DirectorySourceId) &&
            x.Kind == DirectoryObjectKind.User && !x.IsMissing);
        var candidates = await users.Where(x => ids.Contains(x.ObjectGuid))
            .Select(x => new Member(x.DirectorySourceId, x.ObjectGuid, x.ObjectSid, x.Disabled)).ToListAsync();
        var byGuid = candidates.ToLookup(x => x.Id);
        var sids = candidates.Select(x => x.Sid).OfType<string>()
            .Where(s => s.StartsWith("S-1-5-21-", StringComparison.Ordinal)).Distinct().ToArray();
        var bySid = (await users.Where(x => x.ObjectSid != null && sids.Contains(x.ObjectSid))
            .Select(x => new Member(x.DirectorySourceId, x.ObjectGuid, x.ObjectSid, x.Disabled)).ToListAsync())
            .ToLookup(x => x.Sid);

        var identities = new List<(int User, Member Member)>();
        foreach (var key in keys)
        {
            IEnumerable<Member> matches;
            if (key.Cloud)
            {
                if (!Guid.TryParse(key.Source, out var tenant) || !tenants.Contains(tenant)) continue;
                matches = byGuid[key.Id].Where(x => cloud.Contains(x.Source) &&
                    sources[x.Source].RootObjectGuid == tenant && sources[x.Source].LastSuccessfulSyncAtUtc != default);
            }
            else
            {
                if (!int.TryParse(key.Source, out var source) || !ad.Contains(source)) continue;
                matches = byGuid[key.Id].Where(x => x.Source == source);
            }
            var primary = matches.ToArray();
            if (primary.Length != 1 || primary[0].Disabled) continue;
            var member = primary[0];
            if (member.Sid?.StartsWith("S-1-5-21-", StringComparison.Ordinal) == true)
            {
                var sameSid = bySid[member.Sid];
                if (!key.Cloud && sameSid.Count(x => x.Source == member.Source) != 1) continue;
                var linked = sameSid.Where(x => key.Cloud
                    ? ad.Contains(x.Source) && sources[x.Source].LastSuccessfulSyncAtUtc != default
                    : cloud.Contains(x.Source)).ToArray();
                if (linked.Length > 1 || linked.Any(x => x.Disabled)) continue;
                if (linked.Length == 1) identities.Add((key.UserId, linked[0]));
            }
            identities.Add((key.UserId, member));
        }

        var members = identities.Select(x => x.Member.Id).Distinct().ToArray();
        var mappings = await (from m in db.DirectoryEffectiveGroupMemberships
            join mapping in db.Set<AppUserGroupDirectoryMapping>() on new { m.DirectorySourceId, ObjectGuid = m.GroupGuid }
                equals new { mapping.DirectorySourceId, mapping.ObjectGuid }
            join g in db.DirectoryObjects on new { mapping.DirectorySourceId, mapping.ObjectGuid }
                equals new { g.DirectorySourceId, g.ObjectGuid }
            where members.Contains(m.MemberGuid) && g.Kind == DirectoryObjectKind.Group && !g.IsMissing && !g.Disabled
            select new { m.DirectorySourceId, m.MemberGuid, mapping.AppUserGroupId }).ToListAsync();
        var groups = mappings.ToLookup(x => (x.DirectorySourceId, x.MemberGuid), x => x.AppUserGroupId);
        foreach (var (user, member) in identities)
            result[user].UnionWith(groups[(member.Source, member.Id)]);
        return result;
    }
}
