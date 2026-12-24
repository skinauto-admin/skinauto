using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles.Commands;
using SkinAuto.Client.Application.Startup;
using SkinAuto.Client.Infrastructure.Platform;
using SkinAuto.Client.Infrastructure.Profiles;

namespace SkinAuto.Client.Infrastructure.Startup;

internal sealed class StartupBootstrapper(IServiceProvider services, StartupChecks checks, ILogger<StartupBootstrapper> logger)
    : IHostedService
{
    private readonly CancellationTokenSource _stopping = new();
    private Task _checks = Task.CompletedTask;

    // The window opens when this returns, so only what the UI needs on its first paint - which profile is on screen -
    // is awaited here. The rest goes to the background (StartupChecks).
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<EnsureViewedProfileHandler>().HandleAsync(cancellationToken);

        var policy = scope.ServiceProvider.GetRequiredService<IBuyExecutionPolicy>();
        if (policy.CanToggle)
        {
            var settings = await scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync(cancellationToken);
            policy.SetDryRun(settings.DryRun);
            scope.ServiceProvider.GetRequiredService<IConfirmationSendPolicy>().SetDryRun(settings.DryRun);
        }

        logger.Finished();
        _checks = Task.Run(() => RunChecksAsync(_stopping.Token), CancellationToken.None);
    }

    private async Task RunChecksAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<AccountCurrencySync>().EnsureAllAsync(cancellationToken);

            await ShutdownHandoff.WaitForPreviousAsync(cancellationToken);

            // A prior session may have been hard-killed (console closed) before it could cancel its resting orders and
            // listings. The bot is stopped at startup, so those should not be on the venues; take them down per profile
            // before any worker resumes trading. Best-effort - a venue down at startup is retried by the ordinary passes.
            await scope.ServiceProvider.GetRequiredService<ProfileRuntimes>().ForEachAsync(
                profile => profile.GetRequiredService<OrphanedTradeReconciler>().ReconcileAsync(cancellationToken),
                cancellationToken);
            logger.ChecksFinished();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.ChecksFailed(e);
        }
        finally
        {
            // Also on failure: these checks are best-effort, and a Start that waited on them forever would be a bot that
            // can never start.
            checks.Finish();
        }
    }

    // Stopped before the workers and the shutdown teardown (reverse registration order), so the startup sweep is never
    // still cancelling orders while the teardown cancels the same ones.
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stopping.CancelAsync();
        try
        {
            await _checks.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // The host gave up waiting; the checks were cancelled above and end on their own.
        }

        _stopping.Dispose();
    }
}