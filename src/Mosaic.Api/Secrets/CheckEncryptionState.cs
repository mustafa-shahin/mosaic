using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Mosaic.Domain.Secrets;
using Mosaic.Persistence;
using Npgsql;

namespace Mosaic.Api.Secrets;

// runs before the server listens, so a wrong key stops the API at start and not at the first secret it opens
public sealed class CheckEncryptionState(
    IServiceScopeFactory scopeFactory,
    SecretCipher secretCipher,
    TimeProvider clock,
    MasterKey masterKey) : IHostedService
{
    // the canary's boundTo, in place of a secret's id; never changed, or the stored canary would not open
    private static ReadOnlySpan<byte> Label => "mosaic.encryption.canary"u8;

    // the host calls it once at start and waits for it, so an exception here stops the API with its message
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // the context belongs to a scope, and at start there is no request that would make one
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();

        // every migration of this build must be applied, or the tables read below may not exist
        var pendingMigrations = await ReadPendingMigrationsAsync(database, cancellationToken);
        if (pendingMigrations.Any())
        {
            throw new InvalidOperationException(
                $"The database has pending migrations: {string.Join(", ", pendingMigrations)}. "
                + "Apply them, then start the API again.");
        }

        // the one canary row, or null when the table is empty
        var state = await database.EncryptionState.SingleOrDefaultAsync(cancellationToken);

        // an existing canary must open with the configured key, or the start stops here
        if (state is not null)
        {
            Verify(state.Canary);
        }

        // the canary proves the key with one value; this checks the key id of every value in secrets
        await ValidateSecretKeyIdsAsync(database, masterKey.Id, cancellationToken);

        // written last, so a refused start leaves no canary that would lock out the right key
        if (state is null)
        {
            // "canary" sealed under the configured key: 43 bytes of format, key id, nonce, ciphertext and tag
            var canary = secretCipher.Seal("canary"u8, Label);

            // two APIs that start together both get here; the second insert does nothing, and both open the row that won
            await database.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO encryption_state (id, canary, created_at)
                VALUES ({EncryptionState.SingleRowId}, {canary}, {clock.GetUtcNow()})
                ON CONFLICT (id) DO NOTHING
                """,
                cancellationToken);

            state = await database.EncryptionState.SingleAsync(cancellationToken);
            Verify(state.Canary);
        }
    }

    // nothing to stop: the check runs once at start and leaves nothing running
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // stops the start when a value in secrets was sealed under a key id that is not the configured one
    private static async Task ValidateSecretKeyIdsAsync(
        ManagementDbContext database,
        byte[] configuredKeyId,
        CancellationToken cancellationToken)
    {
        // one GROUP BY query: a row per key id, with the number of values sealed under it
        var secretCounts = await database.Secrets
            .GroupBy(secret => secret.KeyId)
            .Select(group => new
            {
                KeyId = group.Key,
                Count = group.Count()
            })
            .ToListAsync(cancellationToken);

        // every key id that differs from the configured key's id, compared byte by byte
        var unknownKeyIds = secretCounts
            .Where(secretCount => !secretCount.KeyId.SequenceEqual(configuredKeyId))
            .ToList();

        // no value needs another key, so the start goes on
        if (unknownKeyIds.Count == 0)
        {
            return;
        }

        // one line per missing key id, such as "Values under the key id 978AA2A03A9BDC6C: 1"
        var details = string.Join(
            Environment.NewLine,
            unknownKeyIds.Select(secretCount =>
                $"Values under the key id {Convert.ToHexString(secretCount.KeyId)}: {secretCount.Count}"));

        // the ids only, never the key, which would end up in the log of whoever starts the API
        throw new InvalidOperationException(
            "Some values in secrets were sealed with a key that is not configured, so the API cannot open them. "
            + $"The key in {MasterKey.Setting} has the id {Convert.ToHexString(configuredKeyId)}.{Environment.NewLine}"
            + details);
    }

    // turns any refusal of the cipher into a message that says what it means for this database
    private void Verify(byte[] canary)
    {
        try
        {
            // the opened word is not compared: the tag matches only for the same key, label and bytes
            secretCipher.Open(canary, Label);
        }
        catch (CryptographicException exception)
        {
            throw new InvalidOperationException(
                $"The canary in encryption_state does not open with the key in {MasterKey.Setting}. This database was "
                + $"created with another key, or the canary was changed. {exception.Message}", exception);
        }
    }

    // turns a server that cannot be reached, or that refuses the login, into a message naming host and port
    private static async Task<IEnumerable<string>> ReadPendingMigrationsAsync(
        ManagementDbContext database,
        CancellationToken cancellationToken)
    {
        try
        {
            return await database.Database.GetPendingMigrationsAsync(cancellationToken);
        }
        catch (NpgsqlException exception)
        {
            // only the host and the port: the connection string also holds the password
            var builder = new NpgsqlConnectionStringBuilder(database.Database.GetConnectionString());

            throw new InvalidOperationException(
                $"The database on {builder.Host}:{builder.Port} cannot be opened. Check that the database "
                + $"server runs and that {PersistenceServices.ConnectionSetting} is right. {exception.Message}",
                exception);
        }
    }
}
