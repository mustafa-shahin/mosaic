using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Mosaic.Domain.Identity;

namespace Mosaic.Api;

// the only place that reads the caller's id from the claims, where SessionAuthenticationHandler put it,
// and the only place that finds the caller's row in the database
internal static class CallerExtensions
{
    // gives null when nobody is signed in, for the two places that run then too: PermissionHandler and the rate limit
    public static Guid? FindCallerId(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier) is { } userId ? Guid.Parse(userId) : null;

    // for an endpoint, where a missing caller would be a bug: it throws, so no endpoint checks for null.
    // the same pair as GetService and GetRequiredService
    public static Guid CallerId(this ClaimsPrincipal user) =>
        user.FindCallerId() ?? throw new InvalidOperationException("Caller has no NameIdentifier claim.");

    // CheckSession loaded this row earlier in the same request, so Find returns it without a query.
    // a caller who passed the session check always has a row, so a missing one is a bug and throws
    public static async Task<User> FindCallerAsync(this DbSet<User> users, Guid callerId, CancellationToken cancellationToken)
    {
        return await users.FindAsync([callerId], cancellationToken)
            ?? throw new InvalidOperationException($"User {callerId} passed the session check but was not found.");
    }
}
