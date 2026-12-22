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

// Value 7 was Generic SNMP. Keep it reserved for existing records.
public enum NetworkDeviceType { Generic, Switch, Router, Firewall, AccessPoint, Ups, Printer }

public sealed class NetworkDependency
{
    public int Id { get; set; }
    public int ParentId { get; set; }
    public int MonitorId { get; set; }
    public int? TargetId { get; set; }
    public int? DeviceId { get; set; }
}

[Flags]
public enum NetworkInheritance { None = 0, DeviceType = 1, Template = 2, Credential = 4, Port = 8, All = 15 }

public sealed class NetworkTarget
{
    // Null preserves legacy assigned-Ping behavior until the next edit. Positive IDs select a specific check.
    public bool OfflineAlerts { get; set; } = true;
    public int? AvailabilityCheckId { get; set; }
    public bool IsService { get; set; }
    public NetworkInheritance Inherit { get; set; }
    public int[] ExcludedChecks { get; set; } = [];
    public int? SnmpTemplateId { get; set; }
    public SnmpTemplate? SnmpTemplate { get; set; }
    public int? ServiceCredentialId { get; set; }
    public int? SnmpCredentialId { get; set; }
    public int SnmpPort { get; set; } = 161;
    public NetworkDeviceType DeviceType { get; set; }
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
    public bool AwaitingRecheck { get; set; }
    public bool? Healthy { get; set; }
    public DateTime? SinceUtc { get; set; }
    public DateTime? CheckedUtc { get; set; }
    public string? HardwareJson { get; set; }
    public string? SnmpSystemJson { get; set; }
    public DateTime? SnmpCollectedUtc { get; set; }
    public int? CertificateDaysRemaining { get; set; }
    public string? CertificateSubject { get; set; }
    public DateTime? CertificateExpiresUtc { get; set; }
    public string? ServiceInfoJson { get; set; }
    public string? FingerprintBaseline { get; set; }
    public double? PacketLoss { get; set; }
    public string[]? DnsAnswers { get; set; }
    public string[]? DnsBaseline { get; set; }
    public string? InternetJson { get; set; }
    public string? Detail { get; set; }
    public double? Milliseconds { get; set; }
}

public sealed class NetworkInterfaceSnapshot
{
    public int TargetId { get; set; }
    public int MonitorId { get; set; }
    public Guid TargetRevision { get; set; }
    public Guid MonitorRevision { get; set; }
    public DateTime CollectedUtc { get; set; }
    public byte[] Payload { get; set; } = [];
}

public sealed class NetworkSample
{
    public string? TemplateMetric { get; set; }
    public string? MetricName { get; set; }
    public string? MetricUnit { get; set; }
    public long Id { get; set; }
    public int TargetId { get; set; }
    public int MonitorId { get; set; }
    public Guid TargetRevision { get; set; }
    public Guid MonitorRevision { get; set; }
    public DateTime AtUtc { get; set; }
    public double Milliseconds { get; set; }
    public double? PacketLoss { get; set; }
    public double? Reading { get; set; }
}

public sealed class NetworkModel : IEntityTypeConfiguration<NetworkProbe>, IEntityTypeConfiguration<NetworkTarget>,
    IEntityTypeConfiguration<NetworkCheckState>, IEntityTypeConfiguration<NetworkSample>, IEntityTypeConfiguration<NetworkDependency>,
    IEntityTypeConfiguration<NetworkInterfaceSnapshot>
{
    public void Configure(EntityTypeBuilder<NetworkInterfaceSnapshot> b)
    {
        b.ToTable("NetworkInterfaceSnapshots");
        b.HasKey(x => new { x.TargetId, x.MonitorId });
        b.HasOne<NetworkCheckState>().WithOne().HasForeignKey<NetworkInterfaceSnapshot>(x => new { x.TargetId, x.MonitorId })
            .OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<NetworkDependency> b)
    {
        b.ToTable("NetworkDependencies", t => t.HasCheckConstraint("CK_NetworkDependencies_Child",
            """num_nonnulls("TargetId", "DeviceId") = 1 AND "ParentId" IS DISTINCT FROM "TargetId" """));
        b.HasIndex(x => new { x.TargetId, x.ParentId }).IsUnique();
        b.HasIndex(x => new { x.DeviceId, x.ParentId }).IsUnique();
        b.HasOne<NetworkTarget>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MonitorDefinition>().WithMany().HasForeignKey(x => x.MonitorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<NetworkTarget>().WithMany().HasForeignKey(x => x.TargetId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
    }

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
        b.Property(n => n.ExcludedChecks).HasDefaultValueSql("ARRAY[]::integer[]");
        b.HasOne(x => x.SnmpTemplate).WithMany().HasForeignKey(x => x.SnmpTemplateId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.SnmpPort).HasDefaultValue(161);
        b.HasOne<ManagedCredential>().WithMany().HasForeignKey(x => x.ServiceCredentialId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ManagedCredential>().WithMany().HasForeignKey(x => x.SnmpCredentialId).OnDelete(DeleteBehavior.Restrict);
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
