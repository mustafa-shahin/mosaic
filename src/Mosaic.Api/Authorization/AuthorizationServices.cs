using Microsoft.AspNetCore.Authorization;

namespace Mosaic.Api.Authorization;

public static class AuthorizationServices
{
    public static IServiceCollection AddPermissions(this IServiceCollection services)
    {
        services.AddSingleton<IPermissionSource, CorePermissionSource>();
        services.AddSingleton<PermissionRegistry>();
        services.AddScoped<IAuthorizationHandler, PermissionHandler>();

        return services;
    }
}
