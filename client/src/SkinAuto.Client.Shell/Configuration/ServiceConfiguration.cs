using SkinAuto.Client.Application;
using SkinAuto.Client.Infrastructure;
using SkinAuto.Client.Infrastructure.Realtime;

namespace SkinAuto.Client.Shell.Configuration;

internal static class ServiceConfiguration
{
    public static IServiceCollection AddClientShell(this IServiceCollection services, IConfiguration configuration)
    {
        var dataDirectory = ClientPaths.ResolveDataDirectory(configuration);

        services.AddClientApplication();
        services.AddClientInfrastructure(configuration, dataDirectory);
        services.AddExceptionHandling();
        services.AddCorsConfiguration(configuration);
        services.AddSingleton<SharedSecret>();

        services.AddClientRealtime();
#if DEBUG
        services.AddClientOpenApi();
#endif

        return services;
    }
}