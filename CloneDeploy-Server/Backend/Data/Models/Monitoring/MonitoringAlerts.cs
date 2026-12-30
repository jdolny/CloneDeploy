using CloneDeploy_Agent.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloneDeploy_Server.Backend.Data.Models;

public enum AlertEventKind
{
    Opened, Escalated, Recovered, Retired, Acknowledged, Note, Muted, Unmuted,
    MaintenanceEnded, Sent, Rejected, Uncertain, Reminder, BaselineAccepted, FileChanged, BaselineChanged, RemediationQueued, RemediationSkipped,
    Flapping, Stabilized, FloodSuppressed
}
public enum MaintenanceRepeat { Once, Daily, Weekly }

public sealed record AffectedSubject(int Id, string Name, int OpenAlerts);
public sealed record OutageImpact(int AffectedCount, int PausedAlerts, List<AffectedSubject> Subjects);

// Names survive deletion or renaming of a monitored resource.
public sealed class MonitorIncident
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int DeviceId { get; set; }
    public string DeviceName { get; set; } = "";
    public int MonitorId { get; set; }
    public string MonitorName { get; set; } = "";
    public Guid Revision { get; set; }
    public MonitorSeverity Severity { get; set; }
    public double? Value { get; set; }
    // Preserve the unit across check edits and removal.
    public Guid? PendingRemediation { get; set; }
    public MonitorType? CheckType { get; set; }
    public string? ValueUnit { get; set; }
    public string FormatValue(double value) => $"{value:0.##}{ValueUnit ?? "%"}";
    public DateTime StartedUtc { get; set; }
    public DateTime ChangedUtc { get; set; }
    public DateTime? ClosedUtc { get; set; }
    public string? FileHash { get; set; }
    public DateTime? BaselineAcceptedUtc { get; set; }
    public bool Flapping { get; set; }
    public DateTime? StabilizedUtc { get; set; }
    public bool Retired { get; set; }
    public string? AcknowledgedBy { get; set; }
    public bool Muted { get; set; }
    public bool InMaintenance { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public OutageImpact? Impact { get; set; }
    public List<MonitorEvent> Events { get; set; } = [];

    public void Record(AlertEventKind kind, DateTime at, string? detail = null, string? actor = null, bool notify = false,
        string? deliveryAddress = null) =>
        Events.Add(new MonitorEvent { IncidentId = Id, AtUtc = at, Kind = kind, Detail = detail, Actor = actor,
            Severity = Severity, Value = Value, DeliveryAddress = deliveryAddress, Pending = notify && !Muted && !InMaintenance });
}

public sealed class MonitorEvent
{
    public long Id { get; set; }
    public Guid IncidentId { get; set; }
    public MonitorIncident Incident { get; set; } = null!;
    public DateTime AtUtc { get; set; }
    public AlertEventKind Kind { get; set; }
    public string? Detail { get; set; }
    public string? Actor { get; set; }
    public MonitorSeverity Severity { get; set; }
    public double? Value { get; set; }
    public string? DeliveryAddress { get; set; }
    public bool Pending { get; set; }
}

public enum MonitoringScope { Selected, All, ManagedDevices, NetworkDevices, Services }

public interface IMonitoringScope
{
    MonitoringScope Scope { get; set; }
    int[] DeviceIds { get; set; }
    int[] GroupIds { get; set; }
    int[] NetworkDeviceIds { get; set; }
    int[] ServiceIds { get; set; }
    int[] ProfileIds { get; set; }
}

public sealed class MonitorNotificationRule : IMonitoringScope
{
    public int Id { get; set; }
    public Guid Revision { get; set; }
    public string Name { get; set; } = "";
    public bool Enabled { get; set; }
    public bool Warning { get; set; } = true;
    public bool Critical { get; set; } = true;
    public bool Opened { get; set; } = true;
    public bool Escalated { get; set; } = true;
    public bool Recovered { get; set; } = true;
    public int RepeatMinutes { get; set; }
    public long AfterEventId { get; set; }
    public int[] DeviceIds { get; set; } = [];
    public int[] GroupIds { get; set; } = [];
    public MonitoringScope Scope { get; set; }
    public int[] NetworkDeviceIds { get; set; } = [];
    public int[] ServiceIds { get; set; } = [];
    public int[] ProfileIds { get; set; } = [];
    public int[] RecipientGroupIds { get; set; } = [];
    public string[] Addresses { get; set; } = [];
}

public sealed class MonitorMaintenance : IMonitoringScope
{
    public int Id { get; set; }
    public Guid Revision { get; set; }
    public string Name { get; set; } = "";
    public bool Enabled { get; set; }
    public DateTime StartUtc { get; set; }
    public int Minutes { get; set; } = 60;
    public MaintenanceRepeat Repeat { get; set; }
    public MonitoringScope Scope { get; set; }
    public int[] NetworkDeviceIds { get; set; } = [];
    public int[] ServiceIds { get; set; } = [];
    public int[] ProfileIds { get; set; } = [];
    public int[] DeviceIds { get; set; } = [];
    public int[] GroupIds { get; set; } = [];

    public bool Includes(DateTime utc)
    {
        if (!Enabled || utc < StartUtc) return false;
        var elapsed = (utc - StartUtc).TotalMinutes;
        return (Repeat switch { MaintenanceRepeat.Daily => elapsed % 1440,
            MaintenanceRepeat.Weekly => elapsed % 10080, _ => elapsed }) < Minutes;
    }
}

public sealed class MonitorDelivery
{
    public long Id { get; set; }
    public long EventId { get; set; }
    public MonitorEvent Event { get; set; } = null!;
    public int RuleId { get; set; }
    public Guid RuleRevision { get; set; }
    public string Address { get; set; } = "";
    public DateTime DueUtc { get; set; }
    public int Reminder { get; set; }
    public int Attempts { get; set; }
    public bool Sending { get; set; }
}

public sealed class MonitoringAlertsModel : IEntityTypeConfiguration<MonitorIncident>, IEntityTypeConfiguration<MonitorEvent>,
    IEntityTypeConfiguration<MonitorNotificationRule>, IEntityTypeConfiguration<MonitorMaintenance>, IEntityTypeConfiguration<MonitorDelivery>
{
    public void Configure(EntityTypeBuilder<MonitorIncident> b)
    {
        b.ToTable("MonitorIncidents");
        b.HasIndex(i => i.PendingRemediation).HasFilter("\"PendingRemediation\" IS NOT NULL");
        b.HasIndex(i => new { i.DeviceId, i.MonitorId }).IsUnique().HasFilter("\"ClosedUtc\" IS NULL");
        b.HasIndex(i => new { i.DeviceId, i.MonitorId, i.ChangedUtc });
        b.HasIndex(i => i.StartedUtc);
        b.HasIndex(i => i.ChangedUtc).HasFilter("\"Flapping\"");
    }
    public void Configure(EntityTypeBuilder<MonitorEvent> b)
    {
        b.ToTable("MonitorEvents");
        b.HasIndex(e => e.Id).HasFilter("\"Pending\"");
        b.HasIndex(e => new { e.IncidentId, e.AtUtc });
        b.HasIndex(e => e.AtUtc).HasFilter("\"DeliveryAddress\" IS NOT NULL");
    }
    public void Configure(EntityTypeBuilder<MonitorDelivery> b)
    {
        b.ToTable("MonitorDeliveries");
        b.HasIndex(d => d.DueUtc);
        b.HasIndex(d => new { d.EventId, d.Address }).IsUnique();
    }
    public void Configure(EntityTypeBuilder<MonitorNotificationRule> b)
    {
        b.ToTable("MonitorNotificationRules");
        b.Property(r => r.Name).HasColumnType("citext");
        b.HasIndex(r => r.Name).IsUnique();
        b.Property(r => r.Revision).IsConcurrencyToken();
    }
    public void Configure(EntityTypeBuilder<MonitorMaintenance> b)
    {
        b.ToTable("MonitorMaintenance");
        b.Property(w => w.Name).HasColumnType("citext");
        b.HasIndex(w => w.Name).IsUnique();
        b.Property(w => w.Revision).IsConcurrencyToken();
    }
}
