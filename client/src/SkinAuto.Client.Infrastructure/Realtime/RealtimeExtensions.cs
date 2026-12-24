using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SkinAuto.Client.Application.Ports;
using System.Text.Json;

namespace SkinAuto.Client.Infrastructure.Realtime;

public static class RealtimeExtensions
{
    public static IServiceCollection AddClientRealtime(this IServiceCollection services)
    {
        services
            .AddSignalR()
            .AddJsonProtocol(o => o.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);
        services.AddSingleton<SignalRUiNotifier>();
        services.Replace(ServiceDescriptor.Singleton<IUiNotifier>(sp => sp.GetRequiredService<SignalRUiNotifier>()));
        return services;
    }

    public static IEndpointRouteBuilder MapClientRealtime(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHub<UpdatesHub>("/hub/updates");
        return endpoints;
    }
}