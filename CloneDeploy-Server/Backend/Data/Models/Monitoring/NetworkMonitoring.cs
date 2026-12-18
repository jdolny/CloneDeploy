using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloneDeploy_Server.Backend.Data.Models;

public sealed class NetworkProbe
{
    public int DeviceId { get; set; }
    public Device Device { get; set; } = null!;
    public Guid Revision { get; set; }
    public DateTime? MissingSinceUtc { get; set; }
    public DateTime? ConfirmedUtc { get; set; }
}

public sealed class NetworkTarget
{
    public int Id { get; set; }
    public Guid Revision { get; set; }
    public Guid CheckRevision { get; set; }
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string? Description { get; set; }
    public bool Enabled { get; set; }
    public int? ProbeId { get; set; }
    public NetworkProbe? Probe { get; set; }
    public List<MonitoringProfile> Profiles { get; set; } = [];
}

public sealed class NetworkCheckState
{
    public int TargetId { get; set; }
    public int MonitorId { get; set; }
    public Guid TargetRevision { get; set; }
    public Guid MonitorRevision { get; set; }
    public DateTime NextUtc { get; set; }
    public Guid Lease { get; set; }
    public bool? Healthy { get; set; }
    public DateTime? SinceUtc { get; set; }
    public DateTime? CheckedUtc { get; set; }
    public string? Detail { get; set; }
    public double? Milliseconds { get; set; }
}

public sealed class NetworkSample
{
    public long Id { get; set; }
    public int TargetId { get; set; }
    public int MonitorId { get; set; }
    public Guid TargetRevision { get; set; }
    public Guid MonitorRevision { get; set; }
    public DateTime AtUtc { get; set; }
    public double Milliseconds { get; set; }
}

public sealed class NetworkModel : IEntityTypeConfiguration<NetworkProbe>, IEntityTypeConfiguration<NetworkTarget>,
    IEntityTypeConfiguration<NetworkCheckState>, IEntityTypeConfiguration<NetworkSample>
{
    public void Configure(EntityTypeBuilder<NetworkProbe> b)
    {
        b.ToTable("NetworkProbes");
        b.HasKey(x => x.DeviceId);
        b.HasOne(x => x.Device).WithOne().HasForeignKey<NetworkProbe>(x => x.DeviceId);
        b.Property(x => x.Revision).IsConcurrencyToken();
    }
    public void Configure(EntityTypeBuilder<NetworkTarget> b)
    {
        b.ToTable("NetworkTargets");
        b.Property(x => x.Name).HasColumnType("citext");
        b.HasIndex(x => x.Name).IsUnique();
        b.Property(x => x.Revision).IsConcurrencyToken();
        b.HasOne(x => x.Probe).WithMany().HasForeignKey(x => x.ProbeId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Profiles).WithMany().UsingEntity("NetworkTargetProfiles",
            r => r.HasOne(typeof(MonitoringProfile)).WithMany().HasForeignKey("ProfileId").OnDelete(DeleteBehavior.Restrict),
            l => l.HasOne(typeof(NetworkTarget)).WithMany().HasForeignKey("TargetId"));
    }
    public void Configure(EntityTypeBuilder<NetworkCheckState> b)
    {
        b.ToTable("NetworkCheckStates");
        b.HasKey(x => new { x.TargetId, x.MonitorId });
        b.HasOne<NetworkTarget>().WithMany().HasForeignKey(x => x.TargetId);
        b.HasOne<MonitorDefinition>().WithMany().HasForeignKey(x => x.MonitorId);
        b.HasIndex(x => x.NextUtc);
        b.Property(x => x.Lease).IsConcurrencyToken();
    }
    public void Configure(EntityTypeBuilder<NetworkSample> b)
    {
        b.ToTable("NetworkSamples");
        b.HasOne<NetworkTarget>().WithMany().HasForeignKey(x => x.TargetId);
        b.HasOne<MonitorDefinition>().WithMany().HasForeignKey(x => x.MonitorId);
        b.HasIndex(x => new { x.TargetId, x.MonitorId, x.AtUtc });
        b.HasIndex(x => x.AtUtc);
    }
}
