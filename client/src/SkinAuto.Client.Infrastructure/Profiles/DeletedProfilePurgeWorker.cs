using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Application.Startup;

namespace SkinAuto.Client.Infrastructure.Profiles;

// Drives DeletedProfilePurge: right after a delete, then every minute for whatever the market would not take down yet.
// Waits out the startup checks first, so it never sweeps while a closing session is still cancelling the same orders.
internal sealed class DeletedProfilePurgeWorker(
    IServiceScopeFactory scopes,
    StartupChecks checks,
    ProfilePurgeSignal signal,
    ILogger<DeletedProfilePurgeWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await checks.WaitAsync(stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                await PurgeAsync(stoppingToken);
                await signal.WaitAsync(Interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Stopping is the normal way out of this loop, not a failure.
        }
    }

    private async Task PurgeAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<DeletedProfilePurge>().RunAsync(cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.PurgeFailed(e);
        }
    }
}