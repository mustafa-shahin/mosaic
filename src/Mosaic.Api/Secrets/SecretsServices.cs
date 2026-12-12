namespace Mosaic.Api.Secrets;

public static class SecretsServices
{
    public static IServiceCollection AddSecrets(this IServiceCollection services, MasterKey masterKey)
    {
        services.AddSingleton(masterKey);
        services.AddSingleton<SecretCipher>();
        services.AddHostedService<CheckEncryptionState>();
        services.AddScoped<SecretStore>();

        return services;
    }
}
