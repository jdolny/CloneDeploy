using CloneDeploy_Agent.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloneDeploy_Server.Backend.Data.Models;

public sealed class MonitorDefinition
{
    public int Id { get; set; }
    public Guid Revision { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public MonitorType Type { get; set; } = MonitorType.CpuUsage;
    public string SettingsJson { get; set; } = MonitorCatalog.Encode(new UsageSettings());
    public int? WindowsScriptId { get; set; }
    public int? MacScriptId { get; set; }
    public int? LinuxScriptId { get; set; }
    public int SampleSeconds { get; set; } = 30;
    public MonitorReporting Reporting { get; set; }
    public int HistoryMinutes { get; set; } = 5;

    public bool AutomaticSnmp { get; set; }
    public bool AutomaticPing { get; set; }
    public bool Local { get; set; }
    public bool ServiceOnly { get; set; }
    public string? BuiltInKey { get; set; }
    public MonitorDefinition Copy() => (MonitorDefinition)MemberwiseClone();
    public MonitorSettings ReadSettings() => MonitorCatalog.Decode(Type, SettingsJson);
    public AgentMonitor ToAgent() => new(Id, Revision, Type, SampleSeconds,
        Reporting == MonitorReporting.AlertsAndHistory ? HistoryMinutes * 60 : 0,
        System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(SettingsJson));
}

public sealed class MonitoringProfile
{
    public int Id { get; set; }
    public Guid Revision { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool Enabled { get; set; }
    public bool Network { get; set; }
    public NetworkDeviceType? DefaultDeviceType { get; set; }
    public int? DefaultTemplateId { get; set; }
    public int? DefaultCredentialId { get; set; }
    public int? DefaultPort { get; set; }
    public MonitorDefinition? DirectCheck { get; set; }
    public int? DirectCheckId { get; set; }
    public PolicyPlatforms Platforms { get; set; } = PolicyPlatforms.All;
    public List<MonitorDefinition> Monitors { get; set; } = [];
    public List<Device> Devices { get; set; } = [];
    public List<DeviceGroup> Groups { get; set; } = [];
}

public sealed class MonitoringModel : IEntityTypeConfiguration<MonitorDefinition>, IEntityTypeConfiguration<MonitoringProfile>
{
    public void Configure(EntityTypeBuilder<MonitorDefinition> b)
    {
        b.ToTable("MonitorDefinitions");
        b.HasIndex(m => m.BuiltInKey).IsUnique();
        b.HasOne<ScriptAction>().WithMany().HasForeignKey(m => m.WindowsScriptId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ScriptAction>().WithMany().HasForeignKey(m => m.MacScriptId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ScriptAction>().WithMany().HasForeignKey(m => m.LinuxScriptId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.SettingsJson).HasColumnType("jsonb");
        b.Property(x => x.Name).HasColumnType("citext");
        b.HasIndex(x => x.Name).IsUnique().HasFilter("\"Local\" = FALSE");
        b.Property(x => x.Revision).IsConcurrencyToken();
    }

    public void Configure(EntityTypeBuilder<MonitoringProfile> b)
    {
        b.ToTable("MonitoringProfiles");
        b.HasOne<SnmpTemplate>().WithMany().HasForeignKey(p => p.DefaultTemplateId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ManagedCredential>().WithMany().HasForeignKey(p => p.DefaultCredentialId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(p => p.DirectCheckId).IsUnique();
        b.HasOne(p => p.DirectCheck).WithMany().HasForeignKey(p => p.DirectCheckId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Name).HasColumnType("citext");
        b.HasIndex(x => x.Name).IsUnique();
        b.Property(x => x.Revision).IsConcurrencyToken();
        b.HasMany(x => x.Monitors).WithMany().UsingEntity("MonitoringProfileMonitors",
            r => r.HasOne(typeof(MonitorDefinition)).WithMany().HasForeignKey("MonitorId").OnDelete(DeleteBehavior.Restrict),
            l => l.HasOne(typeof(MonitoringProfile)).WithMany().HasForeignKey("ProfileId"));
        b.HasMany(x => x.Devices).WithMany().UsingEntity("MonitoringProfileDevices",
            r => r.HasOne(typeof(Device)).WithMany().HasForeignKey("DeviceId"),
            l => l.HasOne(typeof(MonitoringProfile)).WithMany().HasForeignKey("ProfileId"));
        b.HasMany(x => x.Groups).WithMany().UsingEntity("MonitoringProfileGroups",
            r => r.HasOne(typeof(DeviceGroup)).WithMany().HasForeignKey("GroupId"),
            l => l.HasOne(typeof(MonitoringProfile)).WithMany().HasForeignKey("ProfileId"));
    }
}
