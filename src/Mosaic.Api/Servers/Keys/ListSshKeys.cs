using Microsoft.EntityFrameworkCore;
using Mosaic.Api.Validation;
using Mosaic.Contracts;
using Mosaic.Contracts.Servers;
using Mosaic.Persistence;

namespace Mosaic.Api.Servers.Keys;

public sealed class ListSshKeys(ManagementDbContext database, PageRequestValidator validator)
{
    public async Task<PageResult<SshKeyResult>> HandleAsync(PageRequest request, CancellationToken cancellationToken)
    {
        validator.Validate(request).ThrowIfInvalid();

        var totalItems = await database.SshKeys.CountAsync(cancellationToken);

        var items = await database.SshKeys
            .OrderByDescending(key => key.CreatedAt)
            .ThenByDescending(key => key.Id)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(key => new SshKeyResult
            {
                Id = key.Id,
                Name = key.Name,
                Type = key.Algorithm,
                Fingerprint = key.Fingerprint,
                PublicKey = key.PublicKey,
                CreatedAt = key.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        return new PageResult<SshKeyResult>
        {
            Items = items,
            IsEmptyWithoutFilters = totalItems == 0,
            TotalItems = totalItems,
            CurrentPage = request.Page,
            ItemsPerPage = request.PageSize,
        };
    }
}
