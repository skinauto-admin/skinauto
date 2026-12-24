using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SkinAuto.Client.Application.Updates;

namespace SkinAuto.Client.Infrastructure.Updates;

internal sealed class UpdateCheckWorker(IServiceScopeFactory scopeFactory) : BackgroundService
{
    // Anonymous GitHub API calls are capped at 60 an hour per IP, shared with everything else on that network.
    private static readonly TimeSpan Interval = TimeSpan.FromHours(4);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            using var scope = scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<CheckForUpdateHandler>().HandleAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}