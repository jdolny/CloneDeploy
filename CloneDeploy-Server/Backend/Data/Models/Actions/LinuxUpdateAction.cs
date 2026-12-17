using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Enum;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace CloneDeploy_Server.Backend.Data.Models;
/// <summary>Installs Linux updates using the device's configured update source.</summary>
public sealed class LinuxUpdateAction
{
    public int Id { get; set; }
    public Guid Guid { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public string? Description { get; set; }
    // Zero keeps unconfigured drafts and legacy scans non-installing.
    public LinuxUpdateMode Mode { get; set; } = LinuxUpdateMode.Scan;
    public string Packages { get; set; } = "";
    public string Exclusions { get; set; } = "";
    public bool Refresh { get; set; } = true;
    public int Timeout { get; set; } = 120;
    public ActionReference? ActionReference { get; set; }
}
public sealed class LinuxUpdateActionConfiguration : IEntityTypeConfiguration<LinuxUpdateAction>
{
    public void Configure(EntityTypeBuilder<LinuxUpdateAction> builder) =>
        builder.HasOne(x => x.ActionReference).WithOne().HasPrincipalKey<ActionReference>(x => x.ActionGuid)
            .HasForeignKey<LinuxUpdateAction>(x => x.Guid).OnDelete(DeleteBehavior.Cascade);
}
