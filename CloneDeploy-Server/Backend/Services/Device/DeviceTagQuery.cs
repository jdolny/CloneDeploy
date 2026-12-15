using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Enum;

namespace CloneDeploy_Server.Backend.Services;

internal static class DeviceTagQuery
{
    internal sealed class Assignment
    {
        public int DeviceId { get; init; }
        public int TagId { get; init; }
    }

    // Union keeps one row per device and tag even when several sources supply it.
    internal static IQueryable<Assignment> Effective(CloneDeployDbContext db)
    {
        var direct = db.DeviceTags.Select(t => new { t.DeviceId, t.TagId });
        var members = from m in db.DeviceGroupMemberships
                      join t in db.DeviceGroupTags on m.DeviceGroupId equals t.DeviceGroupId
                      where m.DeviceGroup!.Type != DeviceGroupType.AllDevices
                      select new { m.DeviceId, t.TagId };
        var builtIn = from d in DeviceGroupMembershipQuery.AllDevices(db)
                      from t in db.DeviceGroupTags
                      where t.DeviceGroup!.Type == DeviceGroupType.AllDevices
                      select new { DeviceId = d.Id, t.TagId };
        return direct.Union(members).Union(builtIn)
            .Select(t => new Assignment { DeviceId = t.DeviceId, TagId = t.TagId });
    }
}
