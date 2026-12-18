using Mosaic.Contracts;
using Mosaic.Contracts.Servers;
using Mosaic.Desktop.Services.Servers;

namespace Mosaic.Desktop.Features.Servers.SshKeys;

// For the previewer only. A page of keys, because it is the state with the most on screen.
internal static class SshKeysDesignData
{
    public static SshKeysViewModel Ready { get; } = Build();

    private static SshKeysViewModel Build()
    {
        var viewModel = new SshKeysViewModel(new SshKeysApi(DesignContext.Api), DesignContext.Strings);

        // newest first, the order in which the server sends them
        SshKeyResult[] keys =
        [
            Key("Production servers", "SHA256:St/b+OXFU1X9c+KNq7XKbltamDSl0XMTdr3UN5KR+Wc",
                new DateTimeOffset(2026, 12, 14, 9, 20, 0, TimeSpan.Zero)),
            Key("Staging", "SHA256:WrgSgTN7gnrnAAdWV+KpKlor9WpyqpdHxc2LGVMhKJA",
                new DateTimeOffset(2026, 12, 11, 16, 5, 0, TimeSpan.Zero)),
            Key("Backup key", "SHA256:AuxkJHcRxCJcxnWxT9LD8e6ws5ELG3IHuHxNaxyG7tg",
                new DateTimeOffset(2026, 11, 28, 10, 40, 0, TimeSpan.Zero)),
        ];

        viewModel.ShowPage(new PageResult<SshKeyResult>
        {
            Items = keys,
            IsEmptyWithoutFilters = false,
            TotalItems = keys.Length,
            CurrentPage = Paging.FirstPage,
            ItemsPerPage = Paging.DefaultPageSize,
        });

        return viewModel;
    }

    private static SshKeyResult Key(string name, string fingerprint, DateTimeOffset createdAt) => new()
    {
        Name = name,
        Type = "ssh-ed25519",
        Fingerprint = fingerprint,
        CreatedAt = createdAt,

        // the screen shows neither of these two, so any value does
        Id = Guid.NewGuid(),
        PublicKey = string.Empty,
    };
}
