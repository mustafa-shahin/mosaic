using Mosaic.Contracts.Identity;
using Mosaic.Persistence;

namespace Mosaic.Api.Identity.Sessions;

public sealed class GetSession(ManagementDbContext database)
{
    public async Task<SessionResult> HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await database.Users.FindCallerAsync(userId, cancellationToken);

        return UserMapper.ToSessionResult(user);
    }
}
