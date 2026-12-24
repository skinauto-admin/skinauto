using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SkinAuto.Client.Infrastructure.Operators.Tm;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

internal sealed class NameDictionaryWorker(IServiceScopeFactory scopeFactory) : BackgroundService
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(20);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(RefreshInterval);
        try
        {
            await SeedAsync(refresh: false, stoppingToken);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await SeedAsync(refresh: true, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected on shutdown — stop seeding quietly.
        }
    }

    private async Task SeedAsync(bool refresh, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<NameDictionarySeeder>().EnsureSeededAsync(refresh, cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Retry on the next tick.
        }
    }
}