using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Infrastructure.Profiles;

namespace SkinAuto.Client.Infrastructure.Steam;

// A pass per profile, together. Every Steam account has its own queue, and an unconfirmed trade is money parked on the
// venue - so one profile's pass must never wait behind another's.
internal abstract class ProfilePollWorker(ProfileRuntimes runtimes, ILogger logger) : BackgroundService
{
    private const int EscalateAfter = 3;

    protected abstract string Name { get; }

    protected abstract TimeSpan Interval { get; }

    protected abstract Task PassAsync(IServiceProvider services, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var consecutiveFailures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            var polled = await runtimes.ForEachAsync(services => PollAsync(services, stoppingToken), stoppingToken);
            consecutiveFailures = polled.Contains(false) ? consecutiveFailures + 1 : 0;

            // Escalate once it's clearly stuck (not a transient blip): a persistently failing loop means Sending is
            // silently dead, so it must be visible at Error rather than buried in one warning per cycle.
            if (consecutiveFailures >= EscalateAfter)
            {
                logger.LogError("{Poll} has failed {Count} times in a row; Sending is not processing trades.", Name, consecutiveFailures);
            }

            try
            {
                await Task.Delay(PollBackoff.After(Interval, consecutiveFailures), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    // Caught here rather than left to ProfileRuntimes because this loop backs off on failure. Backing every profile off
    // together is deliberate - the budget they are being spared is one per IP, not one each.
    private async Task<bool> PollAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        try
        {
            await PassAsync(services, cancellationToken);
            return true;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogWarning(e, "{Poll} cycle failed for profile {ProfileId}.", Name, services.GetRequiredService<ProfileScope>().Require());
            return false;
        }
    }
}