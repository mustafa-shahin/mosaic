using Avalonia.Controls;
using Mosaic.Contracts;

namespace Mosaic.Desktop.Features.Servers.SshKeys;

public partial class SshKeysView : UserControl
{
    public SshKeysView()
    {
        InitializeComponent();
    }

    // a view model never asks the server by itself, so the view asks when it receives one
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (!Design.IsDesignMode && DataContext is SshKeysViewModel viewModel)
        {
            viewModel.LoadCommand.Execute(Paging.FirstPage);
        }
    }
}
