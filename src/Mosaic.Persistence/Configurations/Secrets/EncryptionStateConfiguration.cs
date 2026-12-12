using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mosaic.Domain.Secrets;

namespace Mosaic.Persistence.Configurations.Secrets;

internal sealed class EncryptionStateConfiguration : IEntityTypeConfiguration<EncryptionState>
{
    public void Configure(EntityTypeBuilder<EncryptionState> builder)
    {
        builder.HasKey(state => state.Id);

        // never generated: with an identity column, an insert that forgot its id would still get 1 on a new database
        builder.Property(state => state.Id).ValueGeneratedNever();

        // the key id inside the canary, cut out at the same place as a secret's
        builder.Property(state => state.CanaryKeyId)
            .HasComputedColumnSql($"substring(canary from 2 for {Secret.KeyIdBytes})", stored: true);

        builder.ToTable(table => table.HasCheckConstraint("ck_encryption_state_single_row", $"id = {EncryptionState.SingleRowId}"));

        builder.ToTable(table => table.HasCheckConstraint("ck_encryption_state_canary_key_id_length", $"octet_length(canary_key_id) = {Secret.KeyIdBytes}"));
    }
}
