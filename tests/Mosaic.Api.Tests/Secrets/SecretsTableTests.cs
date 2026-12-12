using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mosaic.Api.Secrets;
using Mosaic.Domain.Secrets;
using Mosaic.Persistence;
using Npgsql;

namespace Mosaic.Api.Tests.Secrets;

[Collection<PostgresCollectionDefinition>]
[Trait("Requires", "Docker")]
public sealed class SecretsTableTests(PostgresFixture postgres)
{
    // PostgreSQL's code for a write into a generated column; Npgsql has no name for it
    private const string GeneratedAlways = "428C9";

    private static readonly MasterKey Key = MasterKey.Read(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [MasterKey.Setting] = ApiFactory.EncryptionKey })
        .Build());

    [Fact]
    public async Task TheDatabase_FillsTheKeyIdFromTheValue()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var secret = SealedSecret();

        await using (var scope = postgres.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();

            context.Secrets.Add(secret);
            await context.SaveChangesAsync(cancellationToken);
        }

        Assert.Equal(Key.Id, secret.KeyId);
        Assert.Equal(Key.Id, await StoredKeyIdAsync(secret.Id, cancellationToken));
    }

    [Fact]
    public async Task AStoredValue_OpensWithTheIdOfItsRow()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var secret = SealedSecret();

        await using (var scope = postgres.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();

            context.Secrets.Add(secret);
            await context.SaveChangesAsync(cancellationToken);
        }

        await using var readScope = postgres.CreateScope();
        var stored = await readScope.ServiceProvider.GetRequiredService<ManagementDbContext>().Secrets
            .SingleAsync(row => row.Id == secret.Id, cancellationToken);

        Assert.Equal("hello"u8.ToArray(), new SecretCipher(Key).Open(stored.Value, stored.Id.ToByteArray(bigEndian: true)));
    }

    [Fact]
    public async Task AKeyIdWrittenByHand_IsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var secret = SealedSecret();
        await using var scope = postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();

        context.Secrets.Add(secret);
        await context.SaveChangesAsync(cancellationToken);

        byte[] otherKeyId = new byte[Secret.KeyIdBytes];
        var failure = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlAsync(
            $"UPDATE secrets SET key_id = {otherKeyId} WHERE id = {secret.Id}", cancellationToken));

        Assert.Equal(GeneratedAlways, failure.SqlState);
        Assert.Equal(Key.Id, await StoredKeyIdAsync(secret.Id, cancellationToken));
    }

    [Fact]
    public async Task AValueTooShortForAKeyId_IsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();

        context.Secrets.Add(Secret.Create(Guid.CreateVersion7(), [SecretLayout.Format, 0xA4], DateTimeOffset.UtcNow));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(cancellationToken));

        Assert.Equal("ck_secrets_key_id_length", Assert.IsType<PostgresException>(failure.InnerException).ConstraintName);
    }

    private static Secret SealedSecret()
    {
        var id = Guid.CreateVersion7();

        return Secret.Create(id, new SecretCipher(Key).Seal("hello"u8, id.ToByteArray(bigEndian: true)), DateTimeOffset.UtcNow);
    }

    // read in a context of its own, so the answer comes from the table and not from a tracked entity
    private async Task<byte[]> StoredKeyIdAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var scope = postgres.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<ManagementDbContext>().Secrets
            .Where(secret => secret.Id == id)
            .Select(secret => secret.KeyId)
            .SingleAsync(cancellationToken);
    }
}
