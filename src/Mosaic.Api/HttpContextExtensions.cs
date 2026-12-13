using System.Diagnostics;
using System.Net;
using Mosaic.Contracts;
using Mosaic.Domain.Auditing;

namespace Mosaic.Api;

internal static class HttpContextExtensions
{
    public static string CorrelationId(this HttpContext httpContext) =>
        Activity.Current?.TraceId.ToHexString() ?? httpContext.TraceIdentifier;

    public static IPAddress? ClientAddress(this HttpContext httpContext)
    {
        var address = httpContext.Connection.RemoteIpAddress;

        // on a listener for both IPv4 and IPv6, Kestrel reports an IPv4 client as ::ffff:a.b.c.d
        if (address is not null && address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address;
    }

    public static AuditOrigin AuditOrigin(this HttpContext httpContext) =>
        new(httpContext.ClientAddress(), httpContext.CorrelationId());

    // the one place that writes an error answer, so every refusal has the same shape and its trace id.
    // the status is not set here, because each caller has its own: 403, 429 or the one of the exception
    public static async Task WriteErrorAsync(this HttpContext httpContext, ApiError error)
    {
        // the same id stands in the log lines of this request, so the error can be found there
        var response = ApiResponse.Fail(error) with
        {
            TraceId = httpContext.CorrelationId()
        };

        // MosaicJson.Options is the format the desktop reads, and the write stops when the client has gone
        await httpContext.Response.WriteAsJsonAsync(response, MosaicJson.Options, httpContext.RequestAborted);
    }
}
