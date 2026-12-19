using CommunityToolkit.Mvvm.ComponentModel;
using FluentIcons.Common;
using Mosaic.Desktop.Localization;

namespace Mosaic.Desktop.Shell.Navigation;

// What the sidebar binds to, built by NavBuilder with the label already translated.
public sealed partial class NavEntry(NavContribution contribution, string label) : ObservableObject
{
    // the translation key, stable across a language change
    public string Key => contribution.Key;

    public string Label { get; } = label;

    public Symbol Icon => contribution.Icon;

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    public ObservableObject Open(Localizer strings) => contribution.Open(strings);
}

public sealed partial class NavSection(string caption, IReadOnlyList<NavEntry> entries, string key) : ObservableObject
{
    public string Caption { get; } = caption;

    public IReadOnlyList<NavEntry> Entries { get; } = entries;

    // the composition's key, stable across a language change, so the rebuilt shell can close the same sections again
    public string Key { get; } = key;

    // bound both ways to the section's Expander in the sidebar, so a click on the caption changes it
    [ObservableProperty]
    public partial bool IsOpen { get; set; } = true;
}
