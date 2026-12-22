using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloneDeploy_Server.Backend.Data.Models;

public enum PortCondition { Down, Utilization, Speed, Errors }

public sealed class PortWatch
{
    public bool AwaitingRecheck { get; set; }
    public int Id { get; set; }
    public int TargetId { get; set; }
    public NetworkTarget Target { get; set; } = null!;
    public string Address { get; set; } = "";
    public int SnmpPort { get; set; }
    public int Index { get; set; }
    public string Name { get; set; } = "";
    public int InterfaceType { get; set; }
    public Guid Revision { get; set; }
    public Guid Lease { get; set; }
    public bool Enabled { get; set; }
    public int IntervalSeconds { get; set; }
    public string SettingsJson { get; set; } = "";
    public DateTime NextUtc { get; set; }
    public DateTime? ObservedUtc { get; set; }
    public string? ReadingJson { get; set; }
    public double? InBps { get; set; }
    public double? OutBps { get; set; }
    public List<PortAlertRule> Rules { get; set; } = [];
}

public sealed class PortAlertRule
{
    public int Id { get; set; }
    public int WatchId { get; set; }
    public PortWatch Watch { get; set; } = null!;
    public PortCondition Condition { get; set; }
    public DateTime? SinceUtc { get; set; }
    public DateTime? CriticalSinceUtc { get; set; }
}

public sealed class PortSample
{
    public int WatchId { get; set; }
    public DateTime AtUtc { get; set; }
    public double InBps { get; set; }
    public double OutBps { get; set; }
}

public sealed class PortModel : IEntityTypeConfiguration<PortWatch>, IEntityTypeConfiguration<PortAlertRule>,
    IEntityTypeConfiguration<PortSample>
{
    public void Configure(EntityTypeBuilder<PortWatch> b)
    {
        b.ToTable("PortWatches");
        b.HasIndex(w => new { w.TargetId, w.Address, w.SnmpPort, w.Index, w.Name, w.InterfaceType }).IsUnique();
        b.HasIndex(w => w.NextUtc);
        b.Property(w => w.Revision).IsConcurrencyToken();
        b.Property(w => w.Lease).IsConcurrencyToken();
        b.HasOne(w => w.Target).WithMany().HasForeignKey(w => w.TargetId);
    }

    public void Configure(EntityTypeBuilder<PortAlertRule> b)
    {
        b.ToTable("PortAlertRules");
        b.HasOne(r => r.Watch).WithMany(w => w.Rules).HasForeignKey(r => r.WatchId);
        b.HasIndex(r => new { r.WatchId, r.Condition }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<PortSample> b)
    {
        b.ToTable("PortSamples");
        b.HasKey(p => new { p.WatchId, p.AtUtc });
        b.HasIndex(p => p.AtUtc);
        b.HasOne<PortWatch>().WithMany().HasForeignKey(p => p.WatchId);
    }
}
