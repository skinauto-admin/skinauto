using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Bot.Coordinators;

namespace SkinAuto.Client.Application.Profiles;

// Takes a profile's resting orders and listings off the market before its keys and ledger are deleted. Done for any delete:
// once those are gone nothing could ever reach them again, and a forgotten buy order keeps spending.
public sealed class ProfileMarketTeardown(IServiceScopeFactory scopes)
{
    public async Task TakeDownAsync(Guid profileId, CancellationToken cancellationToken)
    {
        using var scope = new ProfileScopeFactory(scopes, profileId).CreateScope();
        await scope.ServiceProvider.GetRequiredService<AutoBidCoordinator>().CancelOrdersAsync(cancellationToken);
        await scope.ServiceProvider.GetRequiredService<AutoSellCoordinator>().CancelListingsAsync(cancellationToken);
    }
}