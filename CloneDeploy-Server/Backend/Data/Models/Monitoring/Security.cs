using CloneDeploy_Agent.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloneDeploy_Server.Backend.Data.Models;

public sealed class DeviceRemediation
{
    public int DeviceId { get; set; }
    public int MonitorId { get; set; }
    public Guid Revision { get; set; }
    public Guid MonitorRevision { get; set; }
    public Guid DeviceGuid { get; set; }
    public Guid ActionGuid { get; set; }
    public required string ContentHash { get; set; }
    public bool Automatic { get; set; }
    public int ApprovedById { get; set; }
}

public sealed class DetectionTemplate
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public MonitorType Type { get; set; }
    public required string SettingsJson { get; set; }
}

public sealed class SecurityModel : IEntityTypeConfiguration<DeviceRemediation>, IEntityTypeConfiguration<DetectionTemplate>
{
    public void Configure(EntityTypeBuilder<DeviceRemediation> b)
    {
        b.ToTable("DeviceRemediations");
        b.HasKey(x => new { x.DeviceId, x.MonitorId });
        b.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<MonitorDefinition>().WithMany().HasForeignKey(x => x.MonitorId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ApprovedById).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<DetectionTemplate> b)
    {
        b.ToTable("DetectionTemplates");
        b.HasIndex(x => new { x.Type, x.Name }).IsUnique();
    }
}
