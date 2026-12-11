using Mosaic.Api.Servers.Keys;

namespace Mosaic.Api.Servers;

public static class ServersServices
{
    public static IServiceCollection AddServers(this IServiceCollection services)
    {
        services.AddSingleton<GenerateSshKeyRequestValidator>();
        services.AddScoped<GenerateSshKey>();

        return services;
    }
}
