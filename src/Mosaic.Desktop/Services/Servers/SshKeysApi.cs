using Mosaic.Contracts;
using Mosaic.Contracts.Servers;

namespace Mosaic.Desktop.Services.Servers;

// the requests of the keys screen: each one builds its address, and ApiClient sends it and reads the answer
public sealed class SshKeysApi(ApiClient api)
{
    private const string Prefix = ApiVersions.V1Path + "/" + SshKeyRoutes.Prefix;

    public Task<ApiResponse<PageResult<SshKeyResult>>> GetKeysAsync(int page, CancellationToken cancellationToken)
    {
        var query = new QueryBuilder().Add(Paging.PageParameter, page);

        return api.GetAsync<PageResult<SshKeyResult>>(Prefix + query, cancellationToken);
    }
}
