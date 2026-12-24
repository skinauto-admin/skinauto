using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Sending;

// Takes delivery of what the bot bought. In p2p the seller sends the offer and the venue only waits for us to accept it.
// Nothing did, so every market.com purchase expired back into a refund while the notification promised it was handled.
//
// Driven by our own purchases rather than the venue's trade list, which measured 2026-10-03 never carries a p2p purchase.
// The purchase record names the seller's offer and the exact copy once the seller has sent.
public sealed class ReceiveCoordinator(
    ISteamConfirmations confirmations,
    ISteamTradeOffers offers,
    IOperatorRegistry operators,
    IConfirmationSendPolicy policy,
    IPurchaseLogStore purchases,
    ITradeLogStore log,
    SettledPurchases settled,
    ILogger<ReceiveCoordinator> logger)
{
    // The seller has five minutes to send and the offer then waits for us; past this a purchase has long resolved.
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(30);

    // Deep enough to reach every purchase in the window even when verbose activity rows sit between them.
    private const int RecentRows = 500;

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        // The same switch that decides whether the purchase notification says the app is accepting the trade, so that
        // sentence stays true either way.
        if (!await confirmations.IsReadyAsync(cancellationToken))
        {
            return;
        }

        var since = DateTimeOffset.UtcNow - Window;
        var recent = (await purchases.ListRecentAsync(RecentRows, cancellationToken))
            .Where(p => p.Status == PurchaseStatus.Purchased && p.Operator != null && p.Timestamp >= since)
            .Where(p => !settled.IsSettled(p.CustomId));

        foreach (var purchase in recent)
        {
            try
            {
                await ReceiveAsync(purchase, cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.ReceiveFailed(purchase.Operator, purchase.CustomId, e);
            }
        }
    }

    private async Task ReceiveAsync(PurchaseLog purchase, CancellationToken cancellationToken)
    {
        var id = purchase.Operator!.Value;
        var item = new ItemRef(purchase.MarketHashName, null, purchase.OperatorRef);
        BuyInfo? info;
        // A buy-order fill carries no reference of ours - the order was placed without one - so the venue is asked by its
        // own item id instead. Only a fill has one on a purchased row.
        if (purchase.MarketItemId is { } itemId && operators.Get(id) is IOperatorBidding bidding)
        {
            info = await bidding.GetFillDeliveryAsync(item, itemId, cancellationToken);
        }
        else if (purchase.MarketItemId is null && operators.Get(id) is IOperatorBuying buying)
        {
            info = await buying.GetPurchaseAsync(item, purchase.CustomId, cancellationToken);
        }
        else
        {
            settled.Settle(purchase.CustomId);
            return;
        }

        if (info == null)
        {
            return;
        }

        // Stage 1 without an offer is the seller yet to send: asked again next pass. Anything else - received, timed out,
        // or a venue that delivers without an offer - is final.
        if (!info.AwaitsAcceptance)
        {
            if (info.Stage != "1")
            {
                settled.Settle(purchase.CustomId);
            }

            return;
        }

        if (await offers.FindAsync(new TradeOfferId(info.TradeOfferId!), cancellationToken) is not { Active: true } offer)
        {
            return;
        }

        // The venue named this offer, and it must also hand over the very copy the venue says we bought - the venue's word
        // alone is not enough to accept something on the user's account.
        if (!offer.IsSafeToAccept || (info.AssetId is { } asset && !offer.Delivers(asset)))
        {
            logger.NotSafeToAccept(id, offer.Id.Value, offer.Giving);
            await log.UpsertAsync(Entry(offer, id, TradeStatus.Failed, "Not accepted: this offer does not match the purchase or asks you to give items."), cancellationToken);
            settled.Settle(purchase.CustomId);
            return;
        }

        if (policy.DryRun)
        {
            logger.WouldAccept(id, offer.Id.Value, offer.Receiving.Count);
            return;
        }

        if (!await offers.AcceptAsync(offer, cancellationToken))
        {
            return;
        }

        await log.UpsertAsync(Entry(offer, id, TradeStatus.Confirmed, $"{purchase.MarketHashName} from {offer.Partner.SteamId64}"), cancellationToken);
        settled.Settle(purchase.CustomId);
        logger.Received(id, offer.Id.Value, offer.Receiving.Count);
    }

    private static TradeLog Entry(IncomingOffer offer, OperatorId id, string status, string summary) => new()
    {
        TradeOfferId = offer.Id.Value,
        Kind = ConfirmationKind.Trade,
        Headline = "Receiving a bought item",
        Summary = summary,
        Partner = offer.Partner.SteamId64.ToString(),
        Direction = TradeDirection.In.ToString().ToLowerInvariant(),
        Operator = id,
        Status = status,
        Resolution = TradeResolution.Auto,
        UpdatedAt = DateTimeOffset.UtcNow,
    };
}