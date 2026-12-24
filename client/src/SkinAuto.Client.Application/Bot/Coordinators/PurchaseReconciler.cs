using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Bot.Coordinators;

// Buy settlement is asynchronous; poll recent purchases whose stage is still unknown and record it, so the purchase
// log reflects progress without blocking the buy loop. Buys that failed in flight are settled here too.
public sealed class PurchaseReconciler(IPurchaseLogStore purchases, IOperatorRegistry operators, IBuyItemStore buyItems)
{
    private static readonly TimeSpan Lookback = TimeSpan.FromDays(1);

    // How long a venue may take to admit to a buy it accepted. Until then "it doesn't know the reference" may just
    // mean "not yet", and giving the quantity back early would let the rule buy the same copy twice.
    private static readonly TimeSpan UnconfirmedGrace = TimeSpan.FromMinutes(5);

    public async Task ReconcileAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var pending = await purchases.ListPendingAsync(now - Lookback, cancellationToken);
        foreach (var log in pending)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                // A system row belongs to no venue and never pends, so there is nothing to reconcile it against.
                if (log.Operator is not { } id)
                {
                    continue;
                }

                var item = new ItemRef(log.MarketHashName, null, log.OperatorRef);
                // A buy-order fill has no reference of ours for the venue to look up - asking by its "order-<id>" label was
                // answered "not found" every tick for a day - so it is asked by the venue's own item id, as on receipt.
                BuyInfo? info;
                if (log.MarketItemId is { } itemId && operators.Get(id) is IOperatorBidding bidding)
                {
                    info = await bidding.GetFillDeliveryAsync(item, itemId, cancellationToken);
                }
                else if (operators.Get(id) is IOperatorBuying buying)
                {
                    info = await buying.GetPurchaseAsync(item, log.CustomId, cancellationToken);
                }
                else
                {
                    continue;
                }
                if (info is not null)
                {
                    if (log.IsUnconfirmed)
                    {
                        log.ConfirmPurchase(info.Stage);
                    }
                    else
                    {
                        log.RecordStage(info.Stage);
                    }

                    await purchases.UpdateAsync(log, cancellationToken);
                }
                else if (log.IsUnconfirmed && now - log.Timestamp > UnconfirmedGrace)
                {
                    await FailAsync(log, id, cancellationToken);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Skip this one; try again next tick.
            }
        }
    }

    private async Task FailAsync(PurchaseLog log, OperatorId id, CancellationToken cancellationToken)
    {
        log.FailUnconfirmed();
        await purchases.UpdateAsync(log, cancellationToken);

        var rules = await buyItems.FindAllForAsync(new ItemKey(id, log.MarketHashName, log.OperatorRef), cancellationToken);
        if (rules.FirstOrDefault() is { } rule)
        {
            rule.ReturnFill();
            await buyItems.UpdateAsync(rule, cancellationToken);
        }
    }
}