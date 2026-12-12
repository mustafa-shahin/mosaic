using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mosaic.Api.Secrets;
using Mosaic.Domain.Secrets;
using Mosaic.Persistence;

namespace Mosaic.Api.Tests.Secrets;

[Collection<PostgresCollectionDefinition>]
[Trait("Requires", "Docker")]
public sealed class SecretStoreTests(PostgresFixture postgres)
{
    private static readonly MasterKey Key = MasterKey.Read(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [MasterKey.Setting] = ApiFactory.EncryptionKey })
        .Build());

    [Fact]
    public async Task AValueFromTheStore_OpensWithTheIdOfItsRow()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Secret secret;

        await using (var scope = postgres.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();

            secret = new SecretStore(context, new SecretCipher(Key)).Create("hello"u8, DateTimeOffset.UtcNow);
            Assert.Equal(EntityState.Added, context.Entry(secret).State);
            await context.SaveChangesAsync(cancellationToken);
        }

        await using var readScope = postgres.CreateScope();
        var stored = await readScope.ServiceProvider.GetRequiredService<ManagementDbContext>().Secrets
            .SingleAsync(row => row.Id == secret.Id, cancellationToken);

        Assert.Equal("hello"u8.ToArray(), new SecretCipher(Key).Open(stored.Value, stored.Id.ToByteArray(bigEndian: true)));
    }
}
