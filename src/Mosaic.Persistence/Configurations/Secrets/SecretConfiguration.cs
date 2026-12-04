using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mosaic.Domain.Secrets;

namespace Mosaic.Persistence.Configurations.Secrets;

internal sealed class SecretConfiguration : IEntityTypeConfiguration<Secret>
{
    public void Configure(EntityTypeBuilder<Secret> builder)
    {
        builder.HasKey(secret => secret.Id);

        // the key id inside the value; SQL counts bytes from 1, so it starts at byte 2, after the format byte
        builder.Property(secret => secret.KeyId)
            .HasComputedColumnSql($"substring(value from 2 for {Secret.KeyIdBytes})", stored: true);

        // the start check counts the values of each key, and a key change finds them by it
        builder.HasIndex(secret => secret.KeyId);

        builder.ToTable(table => table.HasCheckConstraint("ck_secrets_key_id_length", $"octet_length(key_id) = {Secret.KeyIdBytes}"));
    }
}
