using Mosaic.Contracts.Auditing;
using Mosaic.Domain.Auditing;
using Mosaic.Persistence;

namespace Mosaic.Api.Identity.Sessions;

public sealed class SignOutEverywhere(ManagementDbContext database, TimeProvider clock)
{
    public async Task HandleAsync(Guid userId, AuditOrigin auditOrigin, CancellationToken cancellationToken)
    {
        var user = await database.Users.FindCallerAsync(userId, cancellationToken);

        var now = clock.GetUtcNow();

        // the session that asked ends too, because its row holds the old stamp like every other
        user.EndAllSessions();

        var auditActor = new AuditActor(user.Id, user.FullName, user.Email);
        var auditTarget = new AuditTarget(AuditTargets.User, user.Id, user.FullName);
        var auditRow = AuditEntry.Succeeded(AuditActions.SignOutEverywhere, auditActor, auditTarget, auditOrigin, now);

        await database.SaveChangesAsync(auditRow, cancellationToken);
    }
}
