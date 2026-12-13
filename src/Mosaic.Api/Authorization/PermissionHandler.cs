using Microsoft.AspNetCore.Authorization;
using Mosaic.Contracts;
using Mosaic.Contracts.Auditing;
using Mosaic.Domain.Auditing;
using Mosaic.Persistence;

namespace Mosaic.Api.Authorization;

// how this class gets called, since nothing in this project calls it:
// UseAuthorization in Program.cs runs before every endpoint. where it finds [RequirePermission], it asks each
// IAuthorizationHandler registered in AuthorizationServices, and this one answers because its base class names that attribute
public sealed class PermissionHandler(ManagementDbContext database, PermissionRegistry registry, TimeProvider clock) : AuthorizationHandler<RequirePermissionAttribute>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, RequirePermissionAttribute requirement)
    {
        // the caller's id, as the session check wrote it into the claims
        var callerId = context.User.FindCallerId();

        // also called when nobody is signed in; that caller gets 401 anyway, so there is nothing to answer
        if (callerId is null)
        {
            return;
        }

        // for an endpoint the resource is the request; without one nothing can be checked, so nothing is allowed
        if (context.Resource is not HttpContext httpContext)
        {
            return;
        }

        // this method is given no cancellation token, so the request's own is used
        var cancellationToken = httpContext.RequestAborted;

        var caller = await database.Users.FindCallerAsync(callerId.Value, cancellationToken);

        // the roles do not come with the user, and without them only an owner would pass
        await database.Entry(caller).Collection(user => user.Roles).LoadAsync(cancellationToken);

        // "core.servers.manage" becomes its Permission, and a key that is not registered throws
        var permission = registry.Parse(requirement.Key);

        if (caller.ResolvePermissions().Has(permission))
        {
            // the yes; without this call ASP.NET Core answers 403
            context.Succeed(requirement);

            return;
        }

        // from here on it is the no: Succeed is not called, so ASP.NET Core answers 403.
        // no use case runs for this caller, so this is the only place that can write his attempt to the audit trail
        var failedAuditEntry = AuditEntry.Failed(
            AuditActions.AccessDenied,
            ErrorCodes.NotPermitted,
            new AuditActor(caller.Id, caller.FullName, caller.Email),
            target: null,
            httpContext.AuditOrigin(),
            clock.GetUtcNow(),
            [
                new AuditDetail(AuditDetailNames.Permission, requirement.Key),
                // a permission can guard several actions, so the request tells which one was tried, like "POST /v1/ssh-keys"
                new AuditDetail(AuditDetailNames.Request, $"{httpContext.Request.Method} {httpContext.Request.Path}"),
            ]);

        // nothing in the request's context was changed before this line, so the save writes this one row only
        await database.SaveChangesAsync(failedAuditEntry, cancellationToken);
    }
}
