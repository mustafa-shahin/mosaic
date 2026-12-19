using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentIcons.Avalonia;
using FluentIcons.Common;
using Mosaic.Contracts.Identity;
using Mosaic.Contracts.Navigation;
using Mosaic.Desktop.Features.Settings;
using Mosaic.Desktop.Localization;
using Mosaic.Desktop.Services;
using Mosaic.Desktop.Services.Identity;
using Mosaic.Desktop.Shell;
using Mosaic.Desktop.Shell.Navigation;

namespace Mosaic.Desktop.Tests.Shell;

public sealed class ShellViewTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "mosaic-tests", Guid.CreateVersion7().ToString());

    private readonly CurrentSession _session = new();

    // the dashboard checks the API as soon as its view appears, and a check that never answers keeps it quiet
    private ShellViewModel Shell(HttpMessageHandler signOutServer, string language = "en")
    {
        var api = new ApiClient(new HttpClient(new NeverRespondingHandler()) { BaseAddress = new Uri("http://localhost") }, _session);
        var signOut = new SignOut(
            new AuthApi(new ApiClient(new HttpClient(signOutServer) { BaseAddress = new Uri("http://localhost") }, _session)), _session);
        var strings = Localizer.Load(LanguageCatalog.Resolve(language));
        var store = new SettingsStore(_folder);
        var composition = CoreComposition.Build(new DesktopServices(api, store, signOut, new LanguageChoice(store, strings.Language)));
        var person = _session.Start(SignInResults.Ada()).Person;

        return new ShellViewModel(strings, composition, person, signOut);
    }

    private static Window Shown(ShellViewModel shell)
    {
        var window = new Window { Width = 1360, Height = 848, FlowDirection = shell.Strings.FlowDirection, Content = new ShellView { DataContext = shell } };

        window.Show();
        Dispatcher.UIThread.RunJobs();

        return window;
    }

    private static void Click(Window window, Visual target)
    {
        var center = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;

        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    // a section's caption is the ToggleButton that its theme puts above the entries
    private static ToggleButton Caption(Window window, string sectionKey) =>
        window.GetVisualDescendants()
            .OfType<Expander>()
            .Single(expander => expander.DataContext is NavSection section && section.Key == sectionKey)
            .GetVisualDescendants()
            .OfType<ToggleButton>()
            .Single();

    private static async Task Until(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(5);

        while (!condition() && DateTime.UtcNow < until)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    // ShellViewModelTests prove the command swaps the screen. This proves the button reaches the command.
    [Fact]
    public void ClickingANavEntry_OpensItsScreen()
    {
        var shell = Shell(new NeverRespondingHandler());
        var window = Shown(shell);

        var settings = window.GetVisualDescendants()
            .OfType<Button>()
            .Single(button => button.DataContext is NavEntry { Key: "nav.settings" });

        Click(window, settings);

        Assert.IsType<SettingsViewModel>(shell.Current);
    }

    // a click on the caption passes two bindings to reach IsOpen
    [Fact]
    public void ClickingASectionsCaption_ClosesAndReopensIt()
    {
        var shell = Shell(new NeverRespondingHandler());
        var window = Shown(shell);
        var servers = shell.Sections.Single(section => section.Key == NavSections.Servers);
        var caption = Caption(window, NavSections.Servers);

        Click(window, caption);

        Assert.False(servers.IsOpen);

        Click(window, caption);

        Assert.True(servers.IsOpen);
    }

    // the entries stay on the screen while they fade, and the section's theme hides them when the fade is over
    [Fact]
    public async Task ClosingASection_HidesItsEntries_AndOpeningItShowsThemAgain()
    {
        var window = Shown(Shell(new NeverRespondingHandler()));
        var caption = Caption(window, NavSections.Servers);

        var keys = window.GetVisualDescendants()
            .OfType<Button>()
            .Single(button => button.DataContext is NavEntry { Key: NavEntries.SshKeys });

        Click(window, caption);
        await Until(() => !keys.IsEffectivelyVisible);

        Assert.False(keys.IsEffectivelyVisible);

        Click(window, caption);

        Assert.True(keys.IsEffectivelyVisible);
    }

    // Glide starts two frames after the sections are shown, and every section must get the same animation
    [Fact]
    public async Task TheSections_GlideWithOneSharedAnimation()
    {
        var shell = Shell(new NeverRespondingHandler());
        var window = Shown(shell);

        var list = window.GetVisualDescendants()
            .OfType<ItemsControl>()
            .Single(items => items.Classes.Contains("sidebarSections"));

        var pictures = list.GetRealizedContainers().Select(section => ElementComposition.GetElementVisual(section)!).ToList();

        await Until(() => pictures.All(picture => picture.ImplicitAnimations is not null));

        Assert.Equal(shell.Sections.Count, pictures.Count);

        var shared = pictures[0].ImplicitAnimations;

        Assert.NotNull(shared);
        Assert.Contains(nameof(CompositionVisual.Offset), shared);
        Assert.All(pictures, picture => Assert.Same(shared, picture.ImplicitAnimations));
    }

    // an icon is not mirrored with the layout, so in Arabic the arrow that points away from the caption is the left one
    [Theory]
    [InlineData("ar", Symbol.ChevronLeft)]
    [InlineData("en", Symbol.ChevronRight)]
    public void ASectionsArrow_PointsAwayFromItsCaption(string language, Symbol symbol)
    {
        var window = Shown(Shell(new NeverRespondingHandler(), language));

        var arrow = Caption(window, NavSections.Servers).GetVisualDescendants().OfType<SymbolIcon>().Single();

        Assert.Equal(symbol, arrow.Symbol);
    }

    [Fact]
    public void TheChip_ShowsTheInitialsTheNameAndTheEmail()
    {
        var window = Shown(Shell(new NeverRespondingHandler()));

        var chip = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "AccountButton");
        var texts = chip.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();

        Assert.Equal(["AL", "Ada Lovelace", "ada@example.com"], texts);
    }

    [Theory]
    [InlineData("ar", TextAlignment.Right)]
    [InlineData("en", TextAlignment.Start)]
    public void TheChipsEmail_ReadsLeftToRightUnderTheName(string language, TextAlignment alignment)
    {
        var window = Shown(Shell(new NeverRespondingHandler(), language));

        var email = window.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Classes.Contains("accountEmail"));

        Assert.Equal(FlowDirection.LeftToRight, email.FlowDirection);
        Assert.Equal(alignment, email.TextAlignment);
    }

    [Fact]
    public void TheChipsMenu_SignsOut()
    {
        var server = new RecordingHandler(HttpStatusCode.OK, """{"success":true}""");
        var window = Shown(Shell(server));
        var chip = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "AccountButton");

        Click(window, chip);

        var signOut = Assert.Single(Assert.IsType<MenuFlyout>(chip.Flyout).Items.OfType<MenuItem>());

        Assert.Equal("Sign out", signOut.Header);

        signOut.Command!.Execute(signOut.CommandParameter);

        Assert.Null(_session.Current);
        Assert.Equal(ApiPaths.Auth + AuthRoutes.SignOut, server.Path);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }
}
