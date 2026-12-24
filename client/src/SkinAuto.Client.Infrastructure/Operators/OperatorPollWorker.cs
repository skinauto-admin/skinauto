using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Infrastructure.Profiles;

namespace SkinAuto.Client.Infrastructure.Operators;

internal sealed class OperatorPollWorker(ProfileRuntimes runtimes) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var interval = await ScanAsync(stoppingToken);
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

    private async Task<TimeSpan> ScanAsync(CancellationToken cancellationToken)
    {
        var intervals = await runtimes.ForEachAsync(
            async services =>
            {
                await services.GetRequiredService<OperatorScanner>().ScanAsync(cancellationToken);
                return await OperatorCadence.NextTickAsync(services, cancellationToken);
            },
            cancellationToken);

        return intervals.Count == 0 ? OperatorCadence.Idle : intervals.Min();
    }
}