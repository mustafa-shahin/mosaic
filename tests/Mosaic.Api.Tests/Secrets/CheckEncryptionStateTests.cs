using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Mosaic.Api.Secrets;
using Mosaic.Domain.Secrets;
using Mosaic.Persistence;
using Npgsql;

namespace Mosaic.Api.Tests.Secrets;

[Collection<PostgresCollectionDefinition>]
[Trait("Requires", "Docker")]
public sealed class CheckEncryptionStateTests(PostgresFixture postgres, ApiFactory factory) : IClassFixture<ApiFactory>
{
    // the id that MasterKey makes from ApiFactory.EncryptionKey
    private const string TestKeyId = "A44C0F974C17EA31";

    // a second key of 32 bytes, and the id that MasterKey makes from it
    private const string OtherKey = "AQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA=";
    private const string OtherKeyId = "978AA2A03A9BDC6C";

    [Fact]
    public async Task AnEmptyDatabase_GetsACanaryUnderTheConfiguredKey()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = postgres.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();

        await postgres.ResetAsync(cancellationToken);

        using var client = StartApi(ApiFactory.EncryptionKey);

        // StartApi waited for the check, so the canary is already written
        var state = await database.EncryptionState.SingleAsync(cancellationToken);

        Assert.Equal(TestKeyId, Convert.ToHexString(state.CanaryKeyId));
    }

    [Fact]
    public async Task ADatabaseCreatedWithAnotherKey_DoesNotStart()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await postgres.ResetAsync(cancellationToken);

        // the first start, with the other key, writes the canary under 978AA2A03A9BDC6C
        using var client = StartApi(OtherKey);

        // the canary is now under the other key, so a start with the test key must be refused
        var failure = Assert.Throws<InvalidOperationException>(() => StartApi(ApiFactory.EncryptionKey));

        Assert.Contains(OtherKeyId, failure.Message);
    }

    [Fact]
    public async Task AValueUnderAnUnknownKeyId_DoesNotStart()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await postgres.ResetAsync(cancellationToken);

        await AddValueAsync(OtherKeyId, cancellationToken);

        // no canary yet, so only the count can refuse this start
        var failure = Assert.Throws<InvalidOperationException>(() => StartApi(ApiFactory.EncryptionKey));

        Assert.Contains($"Values under the key id {OtherKeyId}: 1", failure.Message);
    }

    [Fact]
    public async Task ARefusedStart_WritesNoCanary()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await postgres.ResetAsync(cancellationToken);

        await AddValueAsync(TestKeyId, cancellationToken);

        // the value is under the test key, so the count refuses a start with the other key
        var failure = Assert.Throws<InvalidOperationException>(() => StartApi(OtherKey));

        Assert.Contains($"Values under the key id {TestKeyId}: 1", failure.Message);

        // the canary is written last, so the refused start left none behind
        await using var scope = postgres.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();

        Assert.False(await database.EncryptionState.AnyAsync(cancellationToken));
    }

    [Fact]
    public void ADatabaseWithoutMigrations_DoesNotStart()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(postgres.ConnectionString) { Database = "never_migrated" }.ConnectionString;

        var failure = Assert.Throws<InvalidOperationException>(() => StartApi(ApiFactory.EncryptionKey, connectionString));

        Assert.Contains("The database has pending migrations", failure.Message);
    }

    [Fact]
    public void AServerThatCannotBeReached_DoesNotStart()
    {
        const string password = "never-in-a-message";

        // nothing listens on port 1, so the start fails at its first database call
        var connection = new NpgsqlConnectionStringBuilder(postgres.ConnectionString) { Port = 1, Password = password };

        var failure = Assert.Throws<InvalidOperationException>(
            () => StartApi(ApiFactory.EncryptionKey, connection.ConnectionString));

        Assert.Contains($"The database on {connection.Host}:1 cannot be opened", failure.Message);

        // no other value contains this word, so finding it means the connection string leaked
        Assert.DoesNotContain(password, failure.Message);
    }

    // ApiFactory removes the check for every test, so each start here adds it back
    private HttpClient StartApi(string encryptionKey, string? connectionString = null)
    {
        return factory.WithWebHostBuilder(builder => builder
                .UseSetting(PersistenceServices.ConnectionSetting, connectionString ?? postgres.ConnectionString)
                .UseSetting("Setup:TokenPath", postgres.SetupTokenPath)
                .UseSetting(MasterKey.Setting, encryptionKey)
                .ConfigureServices(services => services.AddHostedService<CheckEncryptionState>()))
            .CreateClient();
    }

    // one value under the given key id; the format byte and the id are enough, because the count reads only key_id
    private async Task AddValueAsync(string keyId, CancellationToken cancellationToken)
    {
        await using var scope = postgres.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();

        var secret = Secret.Create(
            Guid.CreateVersion7(),
            Convert.FromHexString("01" + keyId),
            DateTimeOffset.UtcNow);

        database.Secrets.Add(secret);
        await database.SaveChangesAsync(cancellationToken);
    }
}
