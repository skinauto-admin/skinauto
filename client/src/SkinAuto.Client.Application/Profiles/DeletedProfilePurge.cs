using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Application.Profiles;

// Finishes the deletes the user was already told are done. A delete must not wait on the market - it can be down for
// minutes - but its resting orders must still come off, or a forgotten buy order keeps spending with no profile left to
// stop it. So the row stays, hidden, until a sweep of its configured items lands, and only then is it removed for good.
// A market that is still down simply leaves it for the next pass, in this session or the next.
public sealed class DeletedProfilePurge(IProfileStore profiles, IServiceScopeFactory scopes, ILogger<DeletedProfilePurge> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        foreach (var profile in await profiles.ListPendingDeletionAsync(cancellationToken))
        {
            // Cleared means its last stop took everything down, so there is nothing on the market to wait for.
            if (!profile.TradesCleared)
            {
                using var scope = new ProfileScopeFactory(scopes, profile.Id).CreateScope();
                if (!await scope.ServiceProvider.GetRequiredService<OrphanedTradeReconciler>().SweepAsync(cancellationToken))
                {
                    logger.PurgeDeferred(profile.Id);
                    continue;
                }
            }

            await profiles.DeleteAsync(profile, cancellationToken);
            logger.Purged(profile.Id);
        }
    }
}