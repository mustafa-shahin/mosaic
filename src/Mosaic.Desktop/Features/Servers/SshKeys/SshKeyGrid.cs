using Avalonia.Controls;

namespace Mosaic.Desktop.Features.Servers.SshKeys;

// the header, the grey rows and every row are one of these, so the columns are written once and always line up
public sealed class SshKeyGrid : Grid
{
    public SshKeyGrid()
    {
        ColumnDefinitions = new ColumnDefinitions("2*,*,3*,*");

        // a star column can shrink to nothing, so the fingerprint, always 50 characters, keeps a minimum width
        ColumnDefinitions[2].MinWidth = 400;
    }
}
