using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mosaic.Api.Secrets;
using Mosaic.Persistence;
using Npgsql;

namespace Mosaic.Api.Tests.Servers;

[Collection<PostgresCollectionDefinition>]
[Trait("Requires", "Docker")]
public sealed class SshKeysTableTests(PostgresFixture postgres)
{
    private static readonly MasterKey Key = MasterKey.Read(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [MasterKey.Setting] = ApiFactory.EncryptionKey })
        .Build());

    [Fact]
    public async Task ASecondNameThatDiffersOnlyInCase_IsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await postgres.ResetAsync(cancellationToken);
        await using var scope = postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();

        StoredSshKeys.Add(context, Key, "Name", DateTimeOffset.UtcNow);
        await context.SaveChangesAsync(cancellationToken);

        StoredSshKeys.Add(context, Key, "name", DateTimeOffset.UtcNow);
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(cancellationToken));

        Assert.Equal("ix_ssh_keys_lower_name", Assert.IsType<PostgresException>(failure.InnerException).ConstraintName);
    }
}
