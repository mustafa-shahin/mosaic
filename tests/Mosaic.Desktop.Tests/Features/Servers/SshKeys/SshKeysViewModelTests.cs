using System.Net;
using Mosaic.Contracts;
using Mosaic.Desktop.Controls;
using Mosaic.Desktop.Features.Servers.SshKeys;
using Mosaic.Desktop.Localization;
using Mosaic.Desktop.Services;
using Mosaic.Desktop.Services.Identity;
using Mosaic.Desktop.Services.Servers;

namespace Mosaic.Desktop.Tests.Features.Servers.SshKeys;

public sealed class SshKeysViewModelTests : IDisposable
{
    private readonly SshKeysServer _server = new();

    [Fact]
    public async Task TheFirstPage_FillsTheRowsThePagerAndTheSummary()
    {
        var viewModel = ViewModel();

        await viewModel.LoadCommand.ExecuteAsync(Paging.FirstPage);

        Assert.Equal(ListState.Ready, viewModel.State);
        Assert.Equal(20, viewModel.Keys.Count);
        Assert.Equal(1, viewModel.CurrentPage);
        Assert.Equal(2, viewModel.TotalPages);
        Assert.Equal("Entries 1 to 20 of 25", viewModel.PageSummary);
        Assert.Equal("Page 1 of 2", viewModel.PagePosition);
        Assert.Equal(["?page=1"], _server.Queries);
    }

    [Fact]
    public async Task TheLastPage_EndsTheSummaryAtTheLastKey()
    {
        var viewModel = ViewModel();

        await viewModel.LoadCommand.ExecuteAsync(2);

        Assert.Equal(5, viewModel.Keys.Count);
        Assert.Equal("Entries 21 to 25 of 25", viewModel.PageSummary);
        Assert.Equal("Page 2 of 2", viewModel.PagePosition);
    }

    [Fact]
    public async Task ARow_HoldsTheNameTheTypeTheFingerprintAndTheDay()
    {
        var viewModel = ViewModel();

        await viewModel.LoadCommand.ExecuteAsync(Paging.FirstPage);

        var row = viewModel.Keys[1];

        Assert.Equal("Key 2", row.Name);
        Assert.Equal("ssh-ed25519", row.Type);
        Assert.Equal(SshKeysServer.Fingerprint, row.Fingerprint);
        Assert.Equal("13 Dec 2026", row.CreatedOn);
    }

    [Fact]
    public async Task WhileAnotherPageLoads_TheRowsOnTheScreenStay()
    {
        var viewModel = ViewModel();

        await viewModel.LoadCommand.ExecuteAsync(Paging.FirstPage);

        _server.Holding = true;

        var loading = viewModel.LoadCommand.ExecuteAsync(2);

        Assert.Equal(ListState.Ready, viewModel.State);
        Assert.Equal(20, viewModel.Keys.Count);

        _server.Release();
        await Finished(loading);

        Assert.Equal(2, viewModel.CurrentPage);
    }

    // the failure message would otherwise stay up until the answer arrives
    [Fact]
    public async Task TryingAgainAfterAFailure_ShowsTheGreyRowsWhileItLoads()
    {
        var viewModel = ViewModel();

        _server.Down = true;
        await viewModel.LoadCommand.ExecuteAsync(Paging.FirstPage);

        Assert.Equal(ListState.Failed, viewModel.State);

        _server.Down = false;
        _server.Holding = true;
        viewModel.TryAgainCommand.Execute(null);

        Assert.Equal(ListState.Loading, viewModel.State);
        Assert.True(viewModel.ShowsColumns);

        _server.Release();
        await Finished(viewModel.LoadCommand.ExecutionTask!);

        Assert.Equal(ListState.Ready, viewModel.State);
    }

    [Fact]
    public async Task AnEmptyList_IsEmpty()
    {
        _server.Answer = page => (HttpStatusCode.OK, SshKeysServer.PageOf(page, 0));

        var viewModel = ViewModel();

        await viewModel.LoadCommand.ExecuteAsync(Paging.FirstPage);

        Assert.Equal(ListState.Empty, viewModel.State);
        Assert.False(viewModel.ShowsColumns);
    }

    // no old row may stay under the failure message
    [Fact]
    public async Task AFailedLoad_GivesTheReasonInTheAppsLanguage_AndDropsTheOldRows()
    {
        var viewModel = ViewModel();

        await viewModel.LoadCommand.ExecuteAsync(Paging.FirstPage);

        _server.Down = true;
        await viewModel.LoadCommand.ExecuteAsync(2);

        Assert.Equal(ListState.Failed, viewModel.State);
        Assert.Equal(viewModel.Strings.Translate(DesktopErrorCodes.ApiUnreachable), viewModel.FailureText);
        Assert.Empty(viewModel.Keys);
    }

    [Fact]
    public async Task ARefusal_IsTranslatedWithTheValuesThatCameWithIt()
    {
        _server.Answer = _ => (HttpStatusCode.BadRequest, """{"error":{"code":"error.too_large","params":{"limit":"100"}}}""");

        var viewModel = ViewModel();

        await viewModel.LoadCommand.ExecuteAsync(Paging.FirstPage);

        Assert.Equal("Use 100 or less.", viewModel.FailureText);
    }

    // the page shown is 1, the page that failed is 2
    [Fact]
    public async Task TryAgain_AsksForThePageThatFailed()
    {
        var viewModel = ViewModel();

        await viewModel.LoadCommand.ExecuteAsync(Paging.FirstPage);

        _server.Down = true;
        await viewModel.LoadCommand.ExecuteAsync(2);

        _server.Down = false;
        _server.Queries.Clear();
        viewModel.TryAgainCommand.Execute(null);
        await Finished(viewModel.LoadCommand.ExecutionTask!);

        Assert.Equal(["?page=2"], _server.Queries);
        Assert.Equal(2, viewModel.CurrentPage);
    }

    // keys went away after the pager was drawn, so page 3 of 25 keys is empty
    [Fact]
    public async Task APagePastTheEnd_ShowsTheLastPageInstead()
    {
        var viewModel = ViewModel();

        await viewModel.LoadCommand.ExecuteAsync(3);

        Assert.Equal(["?page=3", "?page=2"], _server.Queries);
        Assert.Equal(2, viewModel.CurrentPage);
        Assert.Equal(5, viewModel.Keys.Count);
    }

    // the shell disposes the screen it leaves
    [Fact]
    public async Task Dispose_StopsTheLoadOnItsWay()
    {
        _server.Holding = true;

        var viewModel = ViewModel();
        var page = viewModel.LoadCommand.ExecuteAsync(Paging.FirstPage);

        viewModel.Dispose();
        await Finished(page);

        Assert.Equal(1, _server.Cancelled);
        Assert.Empty(viewModel.Keys);
    }

    // a later click cancels the earlier load, so a late answer cannot replace the newer page
    [Fact]
    public async Task TheNewestPageAsked_IsThePageShown()
    {
        _server.Answer = page => (HttpStatusCode.OK, SshKeysServer.PageOf(page, 45));

        var viewModel = ViewModel();

        await viewModel.LoadCommand.ExecuteAsync(Paging.FirstPage);

        _server.Holding = true;
        viewModel.LoadCommand.Execute(2);

        var second = viewModel.LoadCommand.ExecutionTask!;

        Assert.True(viewModel.LoadCommand.CanExecute(3));

        viewModel.LoadCommand.Execute(3);

        var third = viewModel.LoadCommand.ExecutionTask!;

        await Finished(second);
        _server.Release();
        await Finished(third);

        Assert.Equal(1, _server.Cancelled);
        Assert.Equal(3, viewModel.CurrentPage);
    }

    public void Dispose() => _server.Dispose();

    // a load that the code under test should have cancelled would otherwise wait for ever
    private static Task Finished(Task task) => task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

    private SshKeysViewModel ViewModel() =>
        new(new SshKeysApi(new ApiClient(new HttpClient(_server) { BaseAddress = new Uri("http://localhost") }, new CurrentSession())),
            Localizer.Load(LanguageCatalog.Resolve("en"), TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")));
}
