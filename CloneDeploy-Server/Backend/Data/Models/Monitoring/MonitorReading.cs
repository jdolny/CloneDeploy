using CloneDeploy_Agent.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloneDeploy_Server.Backend.Data.Models;

// Summaries and alert transitions share one report ID for safe retries.
public sealed class MonitorReading
{
    public int DeviceId { get; set; }
    public Guid ReportId { get; set; }
    public int MonitorId { get; set; }
    public Guid Revision { get; set; }
    public DateTime ObservedUtc { get; set; }
    public DateTime ReceivedUtc { get; set; }
    public int Count { get; set; }
    public double Minimum { get; set; }
    public double Average { get; set; }
    public double Maximum { get; set; }
    public MonitorSeverity? Previous { get; set; }
    public MonitorSeverity? Current { get; set; }
}

// Preserve open alerts even after the underlying readings expire.
public sealed class ActiveMonitorAlert
{
    public int DeviceId { get; set; }
    public int MonitorId { get; set; }
    public Guid Revision { get; set; }
    public MonitorSeverity Severity { get; set; }
    public DateTime ObservedUtc { get; set; }
}

public sealed class MonitorReadingModel : IEntityTypeConfiguration<MonitorReading>, IEntityTypeConfiguration<ActiveMonitorAlert>
{
    public void Configure(EntityTypeBuilder<MonitorReading> b)
    {
        b.ToTable("MonitorReadings");
        b.HasKey(x => new { x.DeviceId, x.ReportId });
        b.HasIndex(x => new { x.DeviceId, x.MonitorId, x.ObservedUtc });
        b.HasIndex(x => x.ReceivedUtc);
        b.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceId);
        b.HasOne<MonitorDefinition>().WithMany().HasForeignKey(x => x.MonitorId);
    }

    public void Configure(EntityTypeBuilder<ActiveMonitorAlert> b)
    {
        b.ToTable("ActiveMonitorAlerts");
        b.HasKey(x => new { x.DeviceId, x.MonitorId });
        b.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceId);
        b.HasOne<MonitorDefinition>().WithMany().HasForeignKey(x => x.MonitorId);
    }
}
