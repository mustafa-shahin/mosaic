using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mosaic.Api.Secrets;
using Mosaic.Api.Ssh;
using Mosaic.Domain.Servers;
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

    // StoredSshKeys always seals a new secret, so the second key is made by hand to point at the first key's secret
    [Fact]
    public async Task ASecondKeyWithTheSameSecret_IsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await postgres.ResetAsync(cancellationToken);
        await using var scope = postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();

        var first = StoredSshKeys.Add(context, Key, "First", DateTimeOffset.UtcNow);
        await context.SaveChangesAsync(cancellationToken);

        // a context of its own, as a second request has, so only the database knows the first key
        await using var secondScope = postgres.CreateScope();
        var secondContext = secondScope.ServiceProvider.GetRequiredService<ManagementDbContext>();
        var id = Guid.CreateVersion7();
        var pair = SshKeys.GenerateKeyPair(id);

        secondContext.SshKeys.Add(SshKey.Create(
            id, "Second", SshKeys.SshKeyType, pair.PublicLine, pair.Fingerprint, first.PrivateKeySecretId, DateTimeOffset.UtcNow));
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => secondContext.SaveChangesAsync(cancellationToken));

        Assert.Equal("ix_ssh_keys_private_key_secret_id", Assert.IsType<PostgresException>(failure.InnerException).ConstraintName);
    }
}
