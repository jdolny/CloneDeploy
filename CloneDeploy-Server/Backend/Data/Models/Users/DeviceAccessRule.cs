using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloneDeploy_Server.Backend.Data.Models;

// No row means that the principal has no restriction of its own.
public sealed class DeviceAccessRule : IEntityTypeConfiguration<DeviceAccessRule>
{
    public int Id { get; set; }
    public int? AppUserId { get; set; }
    public int? AppUserGroupId { get; set; }
    public int[] IncludedGroups { get; set; } = [];
    public int[] ExcludedGroups { get; set; } = [];
    public Guid Revision { get; set; }

    public void Configure(EntityTypeBuilder<DeviceAccessRule> b)
    {
        b.ToTable("DeviceAccessRules", t => t.HasCheckConstraint("CK_DeviceAccess_Owner",
            """num_nonnulls("AppUserId", "AppUserGroupId") = 1"""));
        b.HasIndex(x => x.AppUserId).IsUnique();
        b.HasIndex(x => x.AppUserGroupId).IsUnique();
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AppUserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<AppUserGroup>().WithMany().HasForeignKey(x => x.AppUserGroupId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Revision).IsConcurrencyToken();
    }
}
