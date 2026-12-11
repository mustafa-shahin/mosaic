using Microsoft.Extensions.DependencyInjection.Extensions;
using Mosaic.Api.Servers.Keys;
using Mosaic.Api.Validation;

namespace Mosaic.Api.Servers;

public static class ServersServices
{
    public static IServiceCollection AddServers(this IServiceCollection services)
    {
        services.AddSingleton<GenerateSshKeyRequestValidator>();
        services.TryAddSingleton<PageRequestValidator>();
        services.AddScoped<GenerateSshKey>();
        services.AddScoped<ListSshKeys>();

        return services;
    }
}
