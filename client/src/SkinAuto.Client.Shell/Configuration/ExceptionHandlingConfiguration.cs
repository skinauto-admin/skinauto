using SkinAuto.Client.Shell.ExceptionHandlers;

namespace SkinAuto.Client.Shell.Configuration;

internal static class ExceptionHandlingConfiguration
{
    public static IServiceCollection AddExceptionHandling(this IServiceCollection services)
    {
        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();
        return services;
    }
}