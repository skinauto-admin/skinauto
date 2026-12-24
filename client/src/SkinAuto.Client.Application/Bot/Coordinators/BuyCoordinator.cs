using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Bot.Coordinators;

public sealed class BuyCoordinator(
    IBuyItemStore watchItems,
    IOperatorRegistry operators,
    IPurchaseLogStore purchases,
    IBuyExecutionPolicy policy,
    IBotState botState,
    AccountCurrencySync currencySync,
    BuyGate gate,
    TradeNotifier notifications,
    ILogger<BuyCoordinator> logger)
{
    public async Task OnListingAsync(FeedListing listing, CancellationToken cancellationToken = default)
    {
        botState.RecordListing();
        if (!botState.Current.Buying)
        {
            return;
        }

        // One connection serves every profile and a venue's channels are per currency, so a frame can arrive priced in a
        // currency this profile does not trade in. Acting on it would compare a threshold against a number in another
        // unit, which is a mispriced buy rather than a missed one.
        if (await currencySync.EnsureAsync(operators.Get(listing.Operator), cancellationToken) != listing.Currency)
        {
            return;
        }

        var candidates = await watchItems.FindCandidatesAsync(ItemKey.For(listing.Operator, listing.Item), cancellationToken);
        foreach (var item in candidates)
        {
            await EvaluateAsync(item, listing.Price, cancellationToken);
        }
    }

    public async Task EvaluateAsync(BuyItem item, decimal? knownPrice = null, CancellationToken cancellationToken = default)
    {
        if (!botState.Current.Buying)
        {
            return;
        }

        var op = operators.Get(item.Operator);
        if (await currencySync.EnsureAsync(op, cancellationToken) is not { } currency)
        {
            return;
        }

        if (!item.MatchesCurrency(currency))
        {
            logger.CurrencyMismatch(item.Operator, item.MarketHashName, item.Currency, currency);
            return;
        }

        var key = item.ToKey();
        if (op is not IOperatorBuying buying)
        {
            return;
        }

        // A feed price already names the cheapest copy, so only a variant (which the feed cannot tell apart) or a
        // cold evaluation has to go ask the venue.
        CheapestOffer? offer;
        if (item.Phase == null && knownPrice is { } known)
        {
            offer = new CheapestOffer(known, null);
        }
        else
        {
            offer = await buying.GetCheapestAsync(item.ToRef(), cancellationToken);
            if (offer == null)
            {
                return;
            }
        }

        var price = offer.Price;
        logger.Evaluating(item.Operator, item.MarketHashName, price);
        if (!item.ShouldSnipeAt(price))
        {
            return;
        }

        using var _ = await gate.EnterAsync(cancellationToken);
        if (await watchItems.GetAsync(item.Id, cancellationToken) is not { } current || !current.ShouldSnipeAt(price))
        {
            return;
        }

        item = current;
        var reference = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;

        if (policy.DryRun)
        {
            await purchases.AddAsync(PurchaseLog.Create(key, price, currency, reference, PurchaseStatus.DryRun, now), cancellationToken);
            await RecordFillAsync(item, cancellationToken);
            logger.DryRunSnipe(item.Operator, item.MarketHashName, price, item.Quantity);
            return;
        }

        BuyResult result;
        try
        {
            result = offer.OfferId is { } offerId
                ? await buying.BuyOfferAsync(item.ToRef(), offerId, price, reference, cancellationToken)
                : await buying.BuyAsync(item.ToRef(), item.MaxPrice, reference, cancellationToken);
        }
        catch (Exception e)
        {
            // The request may have reached the venue before it failed, so the copy may be ours. Counting it stops the next
            // listing buying a second one; the reconciler asks the venue by reference and settles it either way. Written
            // without the caller's token, which may be the very thing that just cancelled.
            await purchases.AddAsync(PurchaseLog.Create(key, price, currency, reference, PurchaseStatus.Unconfirmed, now), CancellationToken.None);
            await RecordFillAsync(item, CancellationToken.None);
            logger.BuyUnconfirmed(item.Operator, item.MarketHashName, price, e);
            cancellationToken.ThrowIfCancellationRequested();
            return;
        }

        var status = result.Success ? PurchaseStatus.Purchased : PurchaseStatus.Failed;
        await purchases.AddAsync(PurchaseLog.Create(key, price, currency, reference, status, now), cancellationToken);

        if (result.Success)
        {
            await RecordFillAsync(item, cancellationToken);
            await notifications.PurchasedAsync(item.Operator, item.MarketHashName, price, cancellationToken);
            logger.Sniped(item.Operator, item.MarketHashName, price, item.Quantity);
        }
        else
        {
            logger.BuyFailed(item.Operator, item.MarketHashName, price, result.Error);
        }
    }

    private async Task RecordFillAsync(BuyItem item, CancellationToken cancellationToken)
    {
        item.RecordFill();
        await watchItems.UpdateAsync(item, cancellationToken);
    }
}