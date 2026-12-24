using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Infrastructure.Profiles;

namespace SkinAuto.Client.Infrastructure.Operators;

internal sealed class PurchaseReconcileWorker(ProfileRuntimes runtimes) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await runtimes.ForEachAsync(
                services => services.GetRequiredService<PurchaseReconciler>().ReconcileAsync(stoppingToken),
                stoppingToken);
        }
    }
}