using System.Reflection;
using CloneDeploy_Server.Backend.Enum;
using CloneDeploy_Server.Backend.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace CloneDeploy_Server.Backend.Data;

// A separate EF model keeps the original SQL for unrestricted users and workers.
internal sealed class DeviceModelKey : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime) =>
        (context.GetType(), context is CloneDeployDbContext { Restricted: true }, designTime);
}

// Read the membership relation without recursing into the filter on DeviceGroupMembership.
internal sealed class ScopeMembership
{
    public int DeviceId { get; set; }
    public int DeviceGroupId { get; set; }
}

public partial class CloneDeployDbContext
{
    internal DeviceScope? Scope { get; set; }
    internal bool Restricted => Scope != null;
    private static readonly string[] DeviceKeys = ["DeviceId", "TargetDeviceId", "ExistingDeviceId", "AcknowledgedOnDeviceId", "RebootingDeviceId"];

    private void ConfigureDeviceAccess(ModelBuilder builder)
    {
        builder.Entity<Device>().Property<long>("AccessTransaction").HasDefaultValueSql("pg_current_xact_id()::text::bigint");
        if (!Restricted) return;
        builder.Entity<ScopeMembership>().HasNoKey().ToView("DeviceGroupMemberships");
        builder.Entity<Device>().HasQueryFilter(d =>
            EF.Property<long>(d, "AccessTransaction") < Scope!.BeforeTransaction &&
            // Match DeviceGroupMembershipQuery.AllDevices without recursing through Devices.
            ((Scope.IncludeAll && d.ArchivedAtUtc == null && d.ProvisionStatus == DeviceProvisionStatus.Provisioned) ||
                Set<ScopeMembership>().Any(m => m.DeviceId == d.Id && Scope.IncludedGroups.Contains(m.DeviceGroupId))) &&
            !(Scope.ExcludeAll && d.ArchivedAtUtc == null && d.ProvisionStatus == DeviceProvisionStatus.Provisioned) &&
            !Set<ScopeMembership>().Any(m => m.DeviceId == d.Id && Scope.ExcludedGroups.Contains(m.DeviceGroupId)));
        builder.Entity<AgentProvisioningRequest>().HasQueryFilter("LinkedDevice", x => x.TargetDeviceId != null);
        builder.Entity<HelpTicketMessage>().HasQueryFilter(m => HelpTickets.Any(t => t.Id == m.TicketId));
        builder.Entity<MonitorEvent>().HasQueryFilter(e => Set<MonitorIncident>().Any(i => i.Id == e.IncidentId));
        builder.Entity<ActionDeployment>().HasQueryFilter(a => DeviceTasks.Any(t => t.DeploymentId == a.Id));
        var filter = typeof(CloneDeployDbContext).GetMethod(nameof(FilterRelated), BindingFlags.NonPublic | BindingFlags.Instance)!;
        foreach (var type in builder.Model.GetEntityTypes().Where(t => t.ClrType != typeof(ScopeMembership) && !t.IsOwned()).ToArray())
            foreach (var key in DeviceKeys)
                if (type.FindProperty(key) is { } property)
                    filter.MakeGenericMethod(type.ClrType).Invoke(this, [builder, key, property.IsNullable, type.HasSharedClrType ? type.Name : null]);
    }

    private void FilterRelated<T>(ModelBuilder builder, string key, bool optional, string? sharedName) where T : class
    {
        var entity = sharedName == null ? builder.Entity<T>() : builder.SharedTypeEntity<T>(sharedName);
        if (optional)
            entity.HasQueryFilter(key, row => EF.Property<int?>(row, key) == null ||
                Devices.Any(d => d.Id == EF.Property<int?>(row, key)));
        else
            entity.HasQueryFilter(key, row => Devices.Any(d => d.Id == EF.Property<int>(row, key)));
    }

    private int[] ChangedDevices()
    {
        var ids = new HashSet<int>();
        foreach (var entry in ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            if (entry.Entity is DeviceGroupMembership or DeviceGroup or DeviceAccessRule ||
                entry is { Entity: Device, State: EntityState.Added })
                throw new UnauthorizedAccessException("Device scope does not allow this operation.");
            if (entry.Entity is Device device) ids.Add(device.Id);
            foreach (var key in DeviceKeys)
            {
                if (entry.Metadata.FindProperty(key) == null) continue;
                var property = entry.Property(key);
                if (property.CurrentValue is int current) ids.Add(current);
                if (entry.State != EntityState.Added && property.OriginalValue is int original) ids.Add(original);
            }
        }
        return ids.ToArray();
    }
}
