using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mosaic.Api.Secrets;
using Mosaic.Api.Servers.Keys;
using Mosaic.Api.Validation;
using Mosaic.Contracts;
using Mosaic.Contracts.Servers;
using Mosaic.Domain.Servers;
using Mosaic.Persistence;

namespace Mosaic.Api.Tests.Servers.Keys;

[Collection<PostgresCollectionDefinition>]
[Trait("Requires", "Docker")]
public sealed class ListSshKeysTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Monday = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private static readonly PageRequest FirstPage = new() { Page = Paging.FirstPage, PageSize = Paging.DefaultPageSize };

    private static readonly MasterKey Key = MasterKey.Read(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [MasterKey.Setting] = ApiFactory.EncryptionKey })
        .Build());

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ThePage_IsNewestFirst()
    {
        await postgres.ResetAsync(Token);
        await Store("Deploy key", Monday);
        await Store("Backup key", Monday.AddHours(2));
        await Store("Build key", Monday.AddHours(1));

        var page = await List(FirstPage);

        Assert.Equal(["Backup key", "Build key", "Deploy key"], page.Items.Select(item => item.Name));
    }

    // sorted by the time alone, keys of one moment could change places between two pages and show twice
    [Fact]
    public async Task KeysOfTheSameMoment_AreNewestIdFirst()
    {
        await postgres.ResetAsync(Token);

        // ids a millisecond apart and stored oldest first, so only the sort by id can turn the order around
        var first = await Store("First key", Monday, Guid.CreateVersion7(Monday));
        var second = await Store("Second key", Monday, Guid.CreateVersion7(Monday.AddMilliseconds(1)));
        var third = await Store("Third key", Monday, Guid.CreateVersion7(Monday.AddMilliseconds(2)));

        var page = await List(FirstPage);

        Assert.Equal([third.Id, second.Id, first.Id], page.Items.Select(item => item.Id));
    }

    [Fact]
    public async Task APage_SkipsTheKeysOfTheEarlierPages()
    {
        await postgres.ResetAsync(Token);

        for (var hour = 1; hour <= 5; hour++)
        {
            await Store($"Key {hour}", Monday.AddHours(hour));
        }

        var page = await List(new PageRequest { Page = 2, PageSize = 2 });

        Assert.Equal(["Key 3", "Key 2"], page.Items.Select(item => item.Name));
        Assert.Equal(5, page.TotalItems);
        Assert.Equal(2, page.ItemsPerPage);
        Assert.Equal(2, page.CurrentPage);
    }

    [Fact]
    public async Task AKey_CarriesItsStoredValues()
    {
        await postgres.ResetAsync(Token);
        var stored = await Store("Deploy key", Monday);

        var item = Assert.Single((await List(FirstPage)).Items);

        Assert.Equal(stored.Id, item.Id);
        Assert.Equal(stored.Name, item.Name);
        Assert.Equal(stored.Algorithm, item.Type);
        Assert.Equal(stored.Fingerprint, item.Fingerprint);
        Assert.Equal(stored.PublicKey, item.PublicKey);
        Assert.Equal(stored.CreatedAt, item.CreatedAt);
    }

    // a page past the end is empty too, but the list still holds a key
    [Fact]
    public async Task TheEmptyFlag_IsTrueOnlyWithoutKeys()
    {
        await postgres.ResetAsync(Token);

        var withoutKeys = await List(FirstPage);
        await Store("Deploy key", Monday);
        var withAKey = await List(FirstPage);
        var pastTheEnd = await List(FirstPage with { Page = 2 });

        Assert.True(withoutKeys.IsEmptyWithoutFilters);
        Assert.False(withAKey.IsEmptyWithoutFilters);
        Assert.Empty(pastTheEnd.Items);
        Assert.False(pastTheEnd.IsEmptyWithoutFilters);
    }

    [Fact]
    public async Task APageBeforeTheFirst_IsRefusedBeforeTheDatabaseIsAsked()
    {
        var log = new StatementLog();

        var refused = await Assert.ThrowsAsync<ValidationException>(() => List(FirstPage with { Page = 0 }, log));

        Assert.Equal(ErrorCodes.TooSmall, Assert.Single(refused.FieldErrors["page"]).Code);
        Assert.Empty(log.Statements);
    }

    private async Task<PageResult<SshKeyResult>> List(PageRequest request, StatementLog? log = null)
    {
        await using var context = postgres.CreateLoggedContext(log ?? new StatementLog());

        return await new ListSshKeys(context, new PageRequestValidator()).HandleAsync(request, Token);
    }

    // each key in its own save, so a test decides the order in which the rows are written
    private async Task<SshKey> Store(string name, DateTimeOffset createdAt, Guid? id = null)
    {
        await using var scope = postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();
        var key = StoredSshKeys.Add(context, Key, name, createdAt, id);

        await context.SaveChangesAsync(Token);

        return key;
    }
}
