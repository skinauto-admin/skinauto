using SkinAuto.Client.Infrastructure.Persistence;

namespace SkinAuto.Client.Shell.Configuration;

internal static class DatabaseConfiguration
{
    public static WebApplication MigrateClientDatabase(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ClientDbInitializer>()
            .InitializeAsync(CancellationToken.None)
            .GetAwaiter()
            .GetResult();

        return app;
    }
}