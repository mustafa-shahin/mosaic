using System.Security.Claims;
using Asp.Versioning;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Mosaic.Api.Authorization;
using Mosaic.Contracts;
using Mosaic.Contracts.Servers;

namespace Mosaic.Api.Servers.Keys;

public static class SshKeyEndpoints
{
    public static IEndpointRouteBuilder MapSshKeys(this IEndpointRouteBuilder endpoints)
    {
        var sshKeys = endpoints.NewVersionedApi()
            .MapGroup(ApiVersions.RouteTemplate + "/" + SshKeyRoutes.Prefix)
            .HasApiVersion(ApiVersionParser.Default.Parse(ApiVersions.V1));

        // the group's own path, so these are POST and GET /v1/ssh-keys
        sshKeys.MapPost("/", GenerateSshKey);
        sshKeys.MapGet("/", ListSshKeys);

        return endpoints;
    }

    [RequirePermission(CorePermissions.ManageServersKey)]
    public static async Task<JsonHttpResult<ApiResponse<SshKeyResult>>> GenerateSshKey(
        ClaimsPrincipal user,
        [FromServices] GenerateSshKey generateSshKey,
        GenerateSshKeyRequest request,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var callerId = user.CallerId();

        var result = await generateSshKey.HandleAsync(callerId, request, httpContext.AuditOrigin(), cancellationToken);

        return TypedResults.Json(ApiResponse.Ok(result), statusCode: StatusCodes.Status201Created);
    }

    [RequirePermission(CorePermissions.ViewServersKey)]
    public static async Task<ApiResponse<PageResult<SshKeyResult>>> ListSshKeys(
        [FromServices] ListSshKeys listSshKeys,
        CancellationToken cancellationToken,
        [FromQuery(Name = Paging.PageParameter)] int page = Paging.FirstPage,
        [FromQuery(Name = Paging.PageSizeParameter)] int pageSize = Paging.DefaultPageSize)
    {
        var request = new PageRequest { Page = page, PageSize = pageSize };

        return ApiResponse.Ok(await listSshKeys.HandleAsync(request, cancellationToken));
    }
}
