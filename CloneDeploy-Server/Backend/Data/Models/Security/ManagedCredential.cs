using CloneDeploy_Agent.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloneDeploy_Server.Backend.Data.Models
{
    public class ManagedCredential
    {
        public int Id { get; set; }

        public string Name { get; set; } = null!;

        public CredentialKind Kind { get; set; }
        public SnmpAuthentication Authentication { get; set; }
        public SnmpPrivacy Privacy { get; set; }
        public string? SnmpSecretEncrypted { get; set; }
        public string? PrivacySecretEncrypted { get; set; }

        public string Username { get; set; } = null!;

        public string PasswordEncrypted { get; set; } = null!;

        public Guid Guid { get; set; } = Guid.NewGuid();

        //navigation properties
        public ICollection<StorageProvider> StorageProviders { get; set; } = [];
    }
    public class ManagedCredentialConfiguration : IEntityTypeConfiguration<ManagedCredential>
    {
        public void Configure(EntityTypeBuilder<ManagedCredential> builder)
        {
            // Ordinary credential consumers must never enumerate or resolve SNMP secrets.
            builder.HasQueryFilter(c => c.Kind == CredentialKind.Password);
            builder.Property(t => t.Name)
                .HasColumnType("citext");

            builder.HasIndex(t => t.Name)
                .IsUnique();
        }
    }
}
