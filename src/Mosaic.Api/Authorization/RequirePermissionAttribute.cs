using Microsoft.AspNetCore.Authorization;

namespace Mosaic.Api.Authorization;

// goes on an endpoint method and names the permission that the caller must have.
// PermissionHandler does the check, before the endpoint method runs
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequirePermissionAttribute(string key) : AuthorizeAttribute, IAuthorizationRequirement, IAuthorizationRequirementData
{
    // the key as text, since an attribute takes only constants and a Permission object is not one
    public string Key { get; } = key;

    // called by ASP.NET Core to learn what the endpoint requires, and the attribute hands over itself
    public IEnumerable<IAuthorizationRequirement> GetRequirements()
    {
        yield return this;
    }
}
