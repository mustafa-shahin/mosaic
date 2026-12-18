using Mosaic.Contracts.Servers;
using Mosaic.Desktop.Localization;

namespace Mosaic.Desktop.Features.Servers.SshKeys;

// one key as the table shows it, with the date already written in the app's language
public sealed record SshKeyRow
{
    public required string Name { get; init; }
    public required string Type { get; init; }
    public required string Fingerprint { get; init; }
    public required string CreatedOn { get; init; }

    public static SshKeyRow From(SshKeyResult key, Localizer strings) => new()
    {
        Name = key.Name,
        Type = key.Type,
        Fingerprint = key.Fingerprint,
        CreatedOn = strings.Date(key.CreatedAt),
    };
}
