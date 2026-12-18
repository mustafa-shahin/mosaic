using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentIcons.Avalonia;
using Mosaic.Desktop.Controls;
using Mosaic.Desktop.Features.Servers.SshKeys;
using Mosaic.Desktop.Localization;
using Mosaic.Desktop.Services;
using Mosaic.Desktop.Services.Identity;
using Mosaic.Desktop.Services.Servers;

namespace Mosaic.Desktop.Tests.Features.Servers.SshKeys;

// SshKeysViewModelTests prove what the screen decides; these prove the window shows it and its controls reach it
public sealed class SshKeysViewTests : IDisposable
{
    private readonly SshKeysServer _server = new();

    [Fact]
    public async Task TheView_AsksForTheFirstPage_WhenItGetsItsViewModel()
    {
        var (window, _) = await Shown();

        Assert.Equal(["?page=1"], _server.Queries);
        Assert.Equal(20, Table(window).ItemCount);
        Assert.True(Table(window).IsEffectivelyVisible);
        Assert.True(PagerOf(window).IsEffectivelyVisible);
        Assert.Empty(VisibleMessages(window));
    }

    // an empty list is not a problem, so its icon keeps the quiet colour
    [Fact]
    public async Task AnEmptyList_ShowsOnlyItsMessage_WithAGreyIcon()
    {
        _server.Answer = page => (HttpStatusCode.OK, SshKeysServer.PageOf(page, 0));

        var (window, viewModel) = await Shown();
        var message = Assert.Single(VisibleMessages(window));
        var icon = IconOf(message);

        Assert.Equal(viewModel.Strings.Translate("ssh_keys.empty_title"), message.Title);
        Assert.Same(window.FindResource(window.ActualThemeVariant, "TextMuted"), icon.Foreground);
        Assert.False(Table(window).IsEffectivelyVisible);
        Assert.False(PagerOf(window).IsEffectivelyVisible);
    }

    [Fact]
    public async Task AFailure_ShowsItsReasonWithARedIcon_AndTryAgainBringsTheRows()
    {
        _server.Down = true;

        var (window, viewModel) = await Shown();
        var message = Assert.Single(VisibleMessages(window));
        var icon = IconOf(message);

        Assert.Equal(viewModel.Strings.Translate("ssh_keys.load_failed"), message.Title);
        Assert.Equal(viewModel.Strings.Translate(DesktopErrorCodes.ApiUnreachable), message.Text);
        Assert.Same(window.FindResource(window.ActualThemeVariant, "StatusBad"), icon.Foreground);

        _server.Down = false;
        Click(window, ButtonIn(message, viewModel.Strings.Translate("ssh_keys.try_again")));
        await Finished(viewModel.LoadCommand.ExecutionTask!);
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(VisibleMessages(window));
        Assert.Equal(20, Table(window).ItemCount);
    }

    [Fact]
    public async Task ClickingAPageNumber_AsksForThatPage()
    {
        var (window, viewModel) = await Shown();

        Click(window, window.GetVisualDescendants().OfType<Button>().Single(button => button.DataContext is PageSlot { Number: 2 }));
        await Finished(viewModel.LoadCommand.ExecutionTask!);

        Assert.Equal(["?page=1", "?page=2"], _server.Queries);
        Assert.Equal(2, viewModel.CurrentPage);
    }

    public void Dispose() => _server.Dispose();

    private static Task Finished(Task task) => task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

    private async Task<(Window Window, SshKeysViewModel ViewModel)> Shown()
    {
        var viewModel = new SshKeysViewModel(
            new SshKeysApi(new ApiClient(new HttpClient(_server) { BaseAddress = new Uri("http://localhost") }, new CurrentSession())),
            Localizer.Load(LanguageCatalog.Resolve("en"), TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")));
        var window = new Window { Width = 1360, Height = 848, Content = new SshKeysView { DataContext = viewModel } };

        window.Show();
        await Finished(viewModel.LoadCommand.ExecutionTask!);
        Dispatcher.UIThread.RunJobs();

        return (window, viewModel);
    }

    private static ListBox Table(Window window) =>
        window.GetVisualDescendants().OfType<ListBox>().Single(list => list.Classes.Contains("table"));

    private static Pager PagerOf(Window window) => window.GetVisualDescendants().OfType<Pager>().Single();

    private static List<StateMessage> VisibleMessages(Window window) =>
        window.GetVisualDescendants().OfType<StateMessage>().Where(message => message.IsVisible).ToList();

    private static SymbolIcon IconOf(StateMessage message) =>
        message.GetVisualDescendants().OfType<SymbolIcon>().Single();

    private static Button ButtonIn(StateMessage message, string text) =>
        message.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, text));

    private static void Click(Window window, Visual target)
    {
        var center = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;

        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
