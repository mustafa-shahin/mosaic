using Mosaic.Contracts;
using Mosaic.Contracts.Auditing;
using Mosaic.Desktop.Services.Auditing;

namespace Mosaic.Desktop.Features.Auditing;

// For the previewer only. A page of entries with the newest one open in the panel, because it is the state with the most on screen.
internal static class AuditLogDesignData
{
    public static AuditLogViewModel DetailsOpen { get; } = Build();

    private static AuditLogViewModel Build()
    {
        var viewModel = new AuditLogViewModel(new AuditApi(DesignContext.Api), DesignContext.Strings, TimeProvider.System);

        // newest first, the order in which the server sends them
        AuditEntryResult[] entries =
        [
            new()
            {
                Id = Guid.NewGuid(),
                OccurredAt = new DateTimeOffset(2026, 12, 14, 9, 31, 0, TimeSpan.Zero),
                Action = AuditActions.SignIn,
                Succeeded = false,
                ErrorCode = ErrorCodes.AccountInactive,
                ActorName = "Jonas Brandt",
                ActorEmail = "jonas@example.com",
                TargetType = AuditTargets.User,
                TargetName = "Jonas Brandt",
                CorrelationId = "592066f69bb50b9ddbf0e8ef83acb28d",
                IPAddress = "203.0.113.24",
            },
            new()
            {
                Id = Guid.NewGuid(),
                OccurredAt = new DateTimeOffset(2026, 12, 14, 9, 20, 0, TimeSpan.Zero),
                Action = AuditActions.GenerateSshKey,
                Succeeded = true,
                ActorName = "Mara Halbert",
                ActorEmail = "mara@example.com",
                TargetType = AuditTargets.SshKey,
                TargetName = "Production servers",
                CorrelationId = "dde2a79572d273459176f8849c6494ba",
                IPAddress = "198.51.100.7",
            },
            new()
            {
                Id = Guid.NewGuid(),
                OccurredAt = new DateTimeOffset(2026, 12, 14, 9, 12, 0, TimeSpan.Zero),
                Action = AuditActions.SignIn,
                Succeeded = true,
                ActorName = "Mara Halbert",
                ActorEmail = "mara@example.com",
                TargetType = AuditTargets.User,
                TargetName = "Mara Halbert",
                CorrelationId = "74d29fd66c2b062216c032f2cda149e8",
                IPAddress = "198.51.100.7",
            },

            // a refused registration names neither a person nor a target
            new()
            {
                Id = Guid.NewGuid(),
                OccurredAt = new DateTimeOffset(2026, 12, 13, 18, 47, 0, TimeSpan.Zero),
                Action = AuditActions.Register,
                Succeeded = false,
                ErrorCode = ErrorCodes.RegistrationClosed,
                CorrelationId = "1febc47d54291df97a845c7c03da3978",
                IPAddress = "203.0.113.99",
            },
        ];

        viewModel.ShowPage(new PageResult<AuditEntryResult>
        {
            Items = entries,
            IsEmptyWithoutFilters = false,
            TotalItems = entries.Length,
            CurrentPage = Paging.FirstPage,
            ItemsPerPage = Paging.DefaultPageSize,
        });

        // the newest row, because a failed sign-in of a known person fills every field of the panel
        viewModel.SelectedEntry = viewModel.Entries[0];

        return viewModel;
    }
}
