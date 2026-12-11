using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Mosaic.Contracts.Auditing;
using Mosaic.Domain.Auditing;
using Mosaic.Persistence;

namespace Mosaic.Api.Tests.Auditing;

[Collection<PostgresCollectionDefinition>]
[Trait("Requires", "Docker")]
public sealed class AuditEntriesTableTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    private static readonly AuditOrigin TestAuditOrigin = new(IPAddress.Parse("203.0.113.7"), "trace-1");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // a renamed property of AuditDetail would write a new key, and older rows would read back empty with no error
    [Fact]
    public async Task AFact_IsStoredAsExactlyThisText()
    {
        await postgres.ResetAsync(Token);

        await Save(AuditEntry.Succeeded(
            AuditActions.GenerateSshKey, null, null, TestAuditOrigin, Now,
            [new AuditDetail(AuditDetailNames.Fingerprint, "SHA256:abc")]));

        Assert.Equal("""[{"Name": "core.ssh_key.fingerprint", "Value": "SHA256:abc"}]""", await StoredDetails());
    }

    [Fact]
    public async Task ARowWithoutFacts_StoresNull()
    {
        await postgres.ResetAsync(Token);

        await Save(AuditEntry.Succeeded(AuditActions.GenerateSshKey, null, null, TestAuditOrigin, Now, []));

        Assert.Null(await StoredDetails());
    }

    private async Task Save(AuditEntry entry)
    {
        await using var scope = postgres.CreateScope();

        await Context(scope).SaveChangesAsync(entry, Token);
    }

    // the column's own text, read past EF, as an older or a newer release would find it
    private async Task<string?> StoredDetails()
    {
        await using var scope = postgres.CreateScope();

        return await Context(scope).Database
            .SqlQuery<string?>($"""SELECT details::text AS "Value" FROM audit_entries""")
            .SingleAsync(Token);
    }

    private static ManagementDbContext Context(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<ManagementDbContext>();
}
