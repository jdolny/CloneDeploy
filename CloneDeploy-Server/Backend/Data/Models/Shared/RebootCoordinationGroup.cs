using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloneDeploy_Server.Backend.Data.Models;

public sealed class RebootCoordinationGroup
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool RequireAllOtherMembers { get; set; } = true;
    public int MinimumAvailablePeers { get; set; } = 1;
    public int CheckinFreshnessMinutes { get; set; } = 5;
    public int StabilizationMinutes { get; set; } = 5;
    public int RecoveryTimeoutMinutes { get; set; } = 30;
    public Guid Revision { get; set; }
    public Guid? ReservationId { get; set; }
    public int? RebootingDeviceId { get; set; }
    public string? RebootingDeviceName { get; set; }
    public string? ReservedBootId { get; set; }
    public DateTime? ReservedAtUtc { get; set; }
    public DateTime? RecoveryStartedAtUtc { get; set; }
    public bool NeedsReview { get; set; }
    public List<RebootCoordinationMember> Members { get; set; } = [];
}

public sealed class RebootCoordinationMember
{
    public int GroupId { get; set; }
    public RebootCoordinationGroup Group { get; set; } = null!;
    public int DeviceId { get; set; }
    public Device Device { get; set; } = null!;
}

public sealed class RebootCoordinationGroupConfiguration : IEntityTypeConfiguration<RebootCoordinationGroup>
{
    public void Configure(EntityTypeBuilder<RebootCoordinationGroup> b)
    {
        b.ToTable("RebootCoordinationGroups", t =>
        {
            t.HasCheckConstraint("CK_RebootCoordinationGroups_Peers", "\"MinimumAvailablePeers\" >= 1");
            t.HasCheckConstraint("CK_RebootCoordinationGroups_Timing", "\"CheckinFreshnessMinutes\" BETWEEN 1 AND 60 AND \"StabilizationMinutes\" BETWEEN 1 AND 60 AND \"RecoveryTimeoutMinutes\" BETWEEN 5 AND 1440 AND \"RecoveryTimeoutMinutes\" > \"StabilizationMinutes\"");
        });
        b.Property(x => x.Name).HasColumnType("citext").IsRequired();
        b.HasIndex(x => x.Name).IsUnique();
        b.Property(x => x.Revision).IsConcurrencyToken();
    }
}
public sealed class RebootCoordinationMemberConfiguration : IEntityTypeConfiguration<RebootCoordinationMember>
{
    public void Configure(EntityTypeBuilder<RebootCoordinationMember> b)
    {
        b.ToTable("RebootCoordinationMembers");
        b.HasKey(x => new { x.GroupId, x.DeviceId });
        b.HasIndex(x => x.DeviceId).IsUnique();
        b.HasOne(x => x.Group).WithMany(x => x.Members).HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
    }
}


public sealed class RebootCoordinationAgentState
{
    public int DeviceId { get; set; }
    public Device Device { get; set; } = null!;
    public string BootId { get; set; } = "";
    public DateTime SeenAtUtc { get; set; }
}
public sealed class RebootCoordinationAgentStateConfiguration : IEntityTypeConfiguration<RebootCoordinationAgentState>
{
    public void Configure(EntityTypeBuilder<RebootCoordinationAgentState> b)
    {
        b.ToTable("RebootCoordinationAgentStates");
        b.HasKey(x => x.DeviceId);
        b.Property(x => x.BootId).HasMaxLength(128);
        b.HasOne(x => x.Device).WithOne().HasForeignKey<RebootCoordinationAgentState>(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
    }
}
