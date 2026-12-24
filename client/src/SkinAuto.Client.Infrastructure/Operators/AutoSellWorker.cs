using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Infrastructure.Profiles;

namespace SkinAuto.Client.Infrastructure.Operators;

internal sealed class AutoSellWorker(ProfileRuntimes runtimes) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var interval = await RunAsync(stoppingToken);
            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    // The shortest cadence any profile asked for. A profile that failed its pass contributes none, so one broken
    // profile cannot drag the others down to the idle interval.
    private async Task<TimeSpan> RunAsync(CancellationToken cancellationToken)
    {
        var intervals = await runtimes.ForEachAsync(
            async services =>
            {
                await services.GetRequiredService<AutoSellCoordinator>().RunAsync(cancellationToken);
                return await OperatorCadence.NextTickAsync(services, cancellationToken);
            },
            cancellationToken);

        return intervals.Count == 0 ? OperatorCadence.Idle : intervals.Min();
    }
}