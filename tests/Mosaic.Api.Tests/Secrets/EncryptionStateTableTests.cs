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
public sealed class EncryptionStateTableTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly MasterKey Key = MasterKey.Read(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [MasterKey.Setting] = ApiFactory.EncryptionKey })
        .Build());

    // the classes of the collection share one database, so no test leaves a canary behind for the next
    public async ValueTask InitializeAsync() => await ClearAsync();

    public async ValueTask DisposeAsync() => await ClearAsync();

    [Fact]
    public async Task TheDatabase_FillsTheCanaryKeyIdFromTheCanary()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var canary = new SecretCipher(Key).Seal("canary"u8, "a label"u8);

        await InsertAsync(EncryptionState.SingleRowId, canary, cancellationToken);

        await using var scope = postgres.CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<ManagementDbContext>().EncryptionState
            .SingleAsync(cancellationToken);

        Assert.Equal(canary, stored.Canary);
        Assert.Equal(Key.Id, stored.CanaryKeyId);
    }

    [Fact]
    public async Task ASecondRow_IsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var canary = new SecretCipher(Key).Seal("canary"u8, "a label"u8);

        var failure = await Assert.ThrowsAsync<PostgresException>(
            () => InsertAsync(EncryptionState.SingleRowId + 1, canary, cancellationToken));

        Assert.Equal("ck_encryption_state_single_row", failure.ConstraintName);
    }

    [Fact]
    public async Task ACanaryTooShortForAKeyId_IsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var failure = await Assert.ThrowsAsync<PostgresException>(
            () => InsertAsync(EncryptionState.SingleRowId, [SecretLayout.Format, 0xA4], cancellationToken));

        Assert.Equal("ck_encryption_state_canary_key_id_length", failure.ConstraintName);
    }

    // an identity column would give such an insert the id 1 on a new database and hide the mistake
    [Fact]
    public async Task AnInsertWithoutTheId_IsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var canary = new SecretCipher(Key).Seal("canary"u8, "a label"u8);
        await using var scope = postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();

        var failure = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlAsync(
            $"INSERT INTO encryption_state (canary, created_at) VALUES ({canary}, {DateTimeOffset.UtcNow})", cancellationToken));

        Assert.Equal(PostgresErrorCodes.NotNullViolation, failure.SqlState);
    }

    private async Task InsertAsync(int id, byte[] canary, CancellationToken cancellationToken)
    {
        await using var scope = postgres.CreateScope();

        await scope.ServiceProvider.GetRequiredService<ManagementDbContext>().Database.ExecuteSqlAsync(
            $"INSERT INTO encryption_state (id, canary, created_at) VALUES ({id}, {canary}, {DateTimeOffset.UtcNow})", cancellationToken);
    }

    private async Task ClearAsync()
    {
        await using var scope = postgres.CreateScope();

        await scope.ServiceProvider.GetRequiredService<ManagementDbContext>().Database
            .ExecuteSqlRawAsync("DELETE FROM encryption_state", TestContext.Current.CancellationToken);
    }
}
