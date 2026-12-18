using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mosaic.Contracts;
using Mosaic.Contracts.Servers;
using Mosaic.Desktop.Controls;
using Mosaic.Desktop.Localization;
using Mosaic.Desktop.Services.Servers;

namespace Mosaic.Desktop.Features.Servers.SshKeys;

public sealed partial class SshKeysViewModel(SshKeysApi api, Localizer strings) : ObservableObject, IDisposable
{
    // the page the last load asked for, which is not always the page on the screen
    private int _askedPage = Paging.FirstPage;

    public Localizer Strings { get; } = strings;

    // the rows of the page on the screen; only a load or the previewer's sample changes them
    [ObservableProperty]
    public partial IReadOnlyList<SshKeyRow> Keys { get; private set; } = [];

    // why the last load did not work, in the app's language
    [ObservableProperty]
    public partial string? FailureText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    [NotifyPropertyChangedFor(nameof(IsFailed))]
    [NotifyPropertyChangedFor(nameof(IsLoading))]
    [NotifyPropertyChangedFor(nameof(ShowsColumns))]
    public partial ListState State { get; set; } = ListState.Loading;

    public bool IsLoading => State == ListState.Loading;
    public bool IsReady => State == ListState.Ready;
    public bool IsEmpty => State == ListState.Empty;
    public bool IsFailed => State == ListState.Failed;

    // the column names stand above real rows and above the grey rows that wait for them
    public bool ShowsColumns => State is ListState.Ready or ListState.Loading;

    // the grey rows that stand in for the table while a page loads with no rows on the screen
    public IReadOnlyList<int> PlaceholderRows { get; } = [1, 2, 3, 4, 5, 6, 7, 8];

    // the pager at the foot of the screen shows these four, and every page that arrives sets them
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PagePosition))]
    public partial int CurrentPage { get; set; } = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PagePosition))]
    public partial int TotalPages { get; set; } = 1;

    public string PagePosition => Strings.Translate("pager.position", new Dictionary<string, string>
    {
        ["page"] = Strings.Number(CurrentPage),
        ["count"] = Strings.Number(TotalPages),
    });

    [ObservableProperty]
    public partial string PageSummary { get; set; } = string.Empty;

    // a new request may start while one still loads: the command cancels the older one first, so the newest wins
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task LoadAsync(int pageNumber, CancellationToken cancellationToken)
    {
        _askedPage = pageNumber;

        // with no rows on the screen, grey rows show until the answer; rows that are on the screen stay and fade
        if (Keys.Count == 0)
        {
            State = ListState.Loading;
        }

        try
        {
            var response = await api.GetKeysAsync(pageNumber, cancellationToken);

            // rows went away after the pager was drawn, so the asked page lies past the end: the last page comes instead
            if (response.Data is { } answer && answer.Items.Count == 0 && answer.TotalItems > 0)
            {
                response = await api.GetKeysAsync(answer.TotalPages, cancellationToken);
            }

            if (response.Success && response.Data is { } page)
            {
                ShowPage(page);
            }
            else
            {
                // the server's code, or this app's own when the answer held neither data nor an error
                var code = response.Error?.Code ?? DesktopErrorCodes.UnexpectedResponse;

                Keys = [];
                FailureText = Strings.TranslateCode(code, response.Error?.Params);
                State = ListState.Failed;
            }
        }
        // a newer load or leaving the screen cancelled this one; if this escaped, the command would rethrow it on the UI thread
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    // the button of the failure message: the same request again
    [RelayCommand]
    private void TryAgain()
    {
        LoadCommand.Execute(_askedPage);
    }

    // puts a page on the screen; a load and the previewer's sample both call it, so it cannot be private
    internal void ShowPage(PageResult<SshKeyResult> page)
    {
        Keys = [.. page.Items.Select(key => SshKeyRow.From(key, Strings))];
        CurrentPage = page.CurrentPage;
        TotalPages = page.TotalPages;
        PageSummary = SummaryOf(page);
        State = page.IsEmptyWithoutFilters ? ListState.Empty : ListState.Ready;
    }

    // the places of the page's first and last row in the whole list, counted from 1
    private string SummaryOf(PageResult<SshKeyResult> page)
    {
        var from = (page.CurrentPage - 1) * page.ItemsPerPage + 1;
        var to = Math.Min(page.CurrentPage * page.ItemsPerPage, page.TotalItems);

        return Strings.Translate("pager.summary", new Dictionary<string, string>
        {
            ["from"] = Strings.Number(from),
            ["to"] = Strings.Number(to),
            ["total"] = Strings.Number(page.TotalItems),
        });
    }

    public void Dispose()
    {
        LoadCommand.Cancel();
    }
}
