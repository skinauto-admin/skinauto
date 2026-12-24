using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Bot.Coordinators;

// The bot cancels its listings and orders when it stops, so a stopped bot should have none resting. A hard kill - the
// console window closed, the process killed - skips that stop, and the in-memory ledger that knew what the bot had
// placed dies with it, so the ordinary "next pass cancels the unwanted" cannot see them either. This runs once at
// startup, before trading resumes, and takes down anything resting for an item the user has configured on a venue.
//
// Scoped to configured items on purpose: the venue's cancel-all takes the items in play, so a listing for a skin the
// user never told the bot about - one they placed by hand - is never touched. A hash the user does configure is one the
// bot manages anyway, so clearing it and letting the next pass relist is the same handoff a normal restart makes.
//
// Skipped for a profile whose last stop already took everything down - the common case, and the one that made every
// startup wait on a full sweep for nothing.
public sealed class OrphanedTradeReconciler(
    IBuyItemStore buyItems,
    ISellItemStore sellItems,
    IOperatorRegistry operators,
    TradeClearance clearance,
    RestingTradeCoverage coverage,
    ILogger<OrphanedTradeReconciler> logger)
{
    public async Task ReconcileAsync(CancellationToken cancellationToken = default)
    {
        if (!await clearance.IsClearedAsync(cancellationToken))
        {
            if (!await SweepAsync(cancellationToken))
            {
                // Left unconfirmed, so this session's stop cannot mark the profile clear over what it failed to reach.
                return;
            }

            await clearance.ClearAsync(cancellationToken);
        }

        coverage.Confirm();
    }

    public async Task<bool> SweepAsync(CancellationToken cancellationToken = default)
    {
        var bids = await buyItems.ListAsync(cancellationToken);
        var sells = await sellItems.ListAsync(cancellationToken);

        var swept = true;
        foreach (var op in operators.All)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await ReconcileVenueAsync(op, bids, sells, cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // A venue we cannot reach at startup is retried by the ordinary passes once trading begins; it must not
                // stop the other venues from being cleaned or the app from finishing startup.
                logger.ReconcileFailed(op.Id, e);
                swept = false;
            }
        }

        return swept;
    }

    private async Task ReconcileVenueAsync(IOperator op, IReadOnlyList<Domain.Trading.BuyItem> bids, IReadOnlyList<Domain.Trading.SellItem> sells, CancellationToken cancellationToken)
    {
        if (op is IOperatorBidding bidding)
        {
            IReadOnlyCollection<ItemRef> refs = [.. bids.Where(b => b.ToKey().Operator == op.Id).Select(b => b.ToRef())];
            if (refs.Count > 0)
            {
                var cleared = await bidding.CancelAllOrdersAsync(refs, cancellationToken);
                logger.OrdersReconciled(op.Id, cleared);
            }
        }

        if (op is IOperatorSelling selling)
        {
            IReadOnlyCollection<ItemRef> refs = [.. sells.Where(s => s.ToKey().Operator == op.Id).Select(s => s.ToRef())];
            if (refs.Count > 0)
            {
                var cleared = await selling.RemoveAllAsync(refs, cancellationToken);
                logger.ListingsReconciled(op.Id, cleared);
            }
        }
    }
}