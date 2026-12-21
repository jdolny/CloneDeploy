using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloneDeploy_Server.Backend.Data.Models;

public sealed class SnmpTemplate
{
    public const int GenericSwitchId = -1;
    public const int GenericSnmpId = -4;

    public static int DefaultFor(NetworkDeviceType? type) =>
        type == NetworkDeviceType.Switch ? GenericSwitchId : GenericSnmpId;

    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string PlanJson { get; set; } = "";
}

public sealed class SnmpTemplateModel : IEntityTypeConfiguration<SnmpTemplate>
{
    public void Configure(EntityTypeBuilder<SnmpTemplate> b)
    {
        b.ToTable("SnmpTemplates");
        b.Property(t => t.Name).HasColumnType("citext");
        b.HasIndex(t => t.Name).IsUnique();
        b.HasData(SnmpLibrary.BuiltIns());
        b.HasData(
            new SnmpTemplate { Id = SnmpTemplate.GenericSwitchId, Name = "Generic Switch",
                PlanJson = """{"Category":"Switch","HostResources":true,"Sensors":true,"Vlans":true,"Power":true}""" },
            new SnmpTemplate { Id = -2, Name = "Cisco IOS (index 1)",
                PlanJson = """{"Category":"Switch","MatchDescription":"Cisco IOS","Cisco":true,"CpuOid":"1.3.6.1.4.1.9.9.109.1.1.1.1.8.1","MemoryOid":"1.3.6.1.4.1.9.9.48.1.1.1.5.1","FreeOid":"1.3.6.1.4.1.9.9.48.1.1.1.6.1","Sensors":true,"Vlans":true,"Power":true}""" },
            new SnmpTemplate { Id = SnmpTemplate.GenericSnmpId, Name = "Generic SNMP",
                PlanJson = """{"HostResources":true,"Sensors":true}""" },
            new SnmpTemplate { Id = -3, Name = "FortiGate",
                PlanJson = """{"Category":"Firewall","MatchObjectId":"1.3.6.1.4.1.12356","MatchDescription":"FortiGate","Metrics":[{"Key":"sessions","Name":"Active sessions","Group":"Firewall","Oid":"1.3.6.1.4.1.12356.101.4.1.8.0"}],"CpuOid":"1.3.6.1.4.1.12356.101.4.1.3.0","MemoryOid":"1.3.6.1.4.1.12356.101.4.1.4.0"}""" });
    }
}
