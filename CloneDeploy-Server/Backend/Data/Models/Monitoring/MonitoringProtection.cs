using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloneDeploy_Server.Backend.Data.Models;

public sealed class MonitoringProtection
{
    public int Id { get; set; } = 1;
    public Guid Revision { get; set; }
    public bool DetectFlapping { get; set; } = true;
    public int Occurrences { get; set; } = 3;
    public int WindowMinutes { get; set; } = 15;
    public int StableMinutes { get; set; } = 30;
    public bool LimitEmail { get; set; }
    public int EmailLimit { get; set; } = 20;
    public int EmailWindowMinutes { get; set; } = 10;

    public MonitoringProtection Copy() => (MonitoringProtection)MemberwiseClone();
}

public sealed class MonitoringProtectionModel : IEntityTypeConfiguration<MonitoringProtection>
{
    public void Configure(EntityTypeBuilder<MonitoringProtection> b)
    {
        b.ToTable("MonitoringProtection");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Revision).IsConcurrencyToken();
        b.HasData(new MonitoringProtection());
    }
}
