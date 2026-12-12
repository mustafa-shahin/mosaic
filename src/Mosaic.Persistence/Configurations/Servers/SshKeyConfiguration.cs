using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mosaic.Domain.Secrets;
using Mosaic.Domain.Servers;

namespace Mosaic.Persistence.Configurations.Servers;

internal sealed class SshKeyConfiguration : IEntityTypeConfiguration<SshKey>
{
    public void Configure(EntityTypeBuilder<SshKey> builder)
    {
        builder.HasKey(sshKey => sshKey.Id);

        builder.Property(sshKey => sshKey.Name)
            .HasMaxLength(SshKey.NameMaxLength);

        // two names that differ only in case get the same lower_name, so the unique index refuses the second
        builder.Property(sshKey => sshKey.LowerName)
            .HasComputedColumnSql("lower(name)", stored: true);
        builder.HasIndex(sshKey => sshKey.LowerName)
            .IsUnique();

        builder.HasIndex(sshKey => sshKey.Fingerprint)
            .IsUnique();

        // one secret per key, and restrict, so the database refuses to delete a secret that a key still uses
        builder.HasOne<Secret>()
            .WithOne()
            .HasForeignKey<SshKey>(sshKey => sshKey.PrivateKeySecretId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
