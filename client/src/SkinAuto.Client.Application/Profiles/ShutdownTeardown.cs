using SkinAuto.Client.Application.Bot.Coordinators;

namespace SkinAuto.Client.Application.Profiles;

// The stop-side half of the startup sweep. Orders first: a forgotten buy order spends money, a forgotten listing only
// sells. Marked clear only when every cancel landed and the ledgers it cancelled from were the whole story - anything
// short of that leaves the profile for the next startup to sweep.
//
// It runs after the window has closed and while a new launch is free to open, so retrying costs nobody a wait. A market
// that stays down through every try leaves the profile dirty, which is exactly what the next startup sweeps.
public sealed class ShutdownTeardown(
    AutoBidCoordinator bids,
    AutoSellCoordinator sells,
    TradeClearance clearance,
    RestingTradeCoverage coverage,
    OrphanedTradeReconciler reconciler,
    TimeProvider time)
{
    public const int Attempts = 3;

    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(10);

    public async Task TakeDownAsync(CancellationToken cancellationToken = default)
    {
        var ordersCleared = await bids.CancelOrdersAsync(cancellationToken);
        var listingsCleared = await sells.CancelListingsAsync(cancellationToken);
        if (ordersCleared && listingsCleared && coverage.Confirmed)
        {
            await clearance.ClearAsync(cancellationToken);
            return;
        }

        // The first try spent the in-memory ledgers, so a retry sweeps every configured item instead.
        for (var attempt = 1; attempt < Attempts; attempt++)
        {
            await Task.Delay(RetryDelay, time, cancellationToken);
            if (await reconciler.SweepAsync(cancellationToken))
            {
                await clearance.ClearAsync(cancellationToken);
                return;
            }
        }
    }
}