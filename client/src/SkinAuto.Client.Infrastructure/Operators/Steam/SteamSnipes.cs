using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// Buying a copy that is already on sale, which on Steam is the snipe path. Shaped around one measured fact: addressing a
// single listing costs a ~186 KB read that cannot sit in a poll loop, so detection and resolution are split.
//
// GetCheapestAsync answers off the order book alone - one cheap request, no listing id - which is enough for the engine
// to decide whether the price is worth acting on. Only BuyAsync, which runs after that decision, pays for the listings
// read. That is the whole reason the venue can be polled at all.
internal sealed class SteamSnipes(
    SteamMarketClient market,
    ISteamConfirmations confirmations,
    SelfHandledConfirmations selfHandled,
    ILogger<SteamSnipes> logger)
{
    public async Task<CheapestOffer?> GetCheapestAsync(ItemRef item, CancellationToken cancellationToken)
    {
        var appId = SteamApps.Require(item.OperatorRef);

        // Cached after the first ever call, and it answers the cheapest question first: a commodity has no individually
        // addressable listing, so there is nothing here to snipe and no reason to read its book.
        var facts = await market.GetItemFactsAsync(appId, item.MarketHashName, cancellationToken);
        if (facts.Commodity)
        {
            logger.CommodityNotSnipeable(item.MarketHashName);
            return null;
        }

        var book = await market.GetBookAsync(appId, item.MarketHashName, cancellationToken);
        if (book.Asks.Count == 0)
        {
            return null;
        }

        // No offer id: the book carries none, and inventing a resolution step here would make every price check cost the
        // expensive read. The engine calls BuyAsync when it wants the copy, and that is where the id is looked up.
        return new CheapestOffer(book.Asks[0].Price, null);
    }

    public Task<BuyResult> BuyAsync(ItemRef item, decimal maxPrice, string reference, CancellationToken cancellationToken) =>
        BuyCheapestAsync(item, maxPrice, requiredListingId: null, cancellationToken);

    public Task<BuyResult> BuyOfferAsync(ItemRef item, string offerId, decimal price, string reference, CancellationToken cancellationToken) =>
        BuyCheapestAsync(item, price, offerId, cancellationToken);

    // Steam settles a purchase inside the buylisting call - the copy is in the inventory when it returns - so there is no
    // later stage to observe. Reporting it terminal is what stops the reconciler polling a finished row for a day.
    public static Task<BuyInfo?> GetPurchaseAsync(ItemRef item, string reference, CancellationToken cancellationToken) =>
        Task.FromResult<BuyInfo?>(new BuyInfo("delivered", null));

    private async Task<BuyResult> BuyCheapestAsync(
        ItemRef item, decimal cap, string? requiredListingId, CancellationToken cancellationToken)
    {
        var appId = SteamApps.Require(item.OperatorRef);
        var facts = await market.GetItemFactsAsync(appId, item.MarketHashName, cancellationToken);
        if (facts.Commodity)
        {
            return new BuyResult(false, null, $"'{item.MarketHashName}' is a commodity and has no listing to buy.");
        }

        SteamListing? cheapest;
        try
        {
            cheapest = await market.GetCheapestListingAsync(facts, cancellationToken);
        }
        catch (SteamQueryRefusedException e)
        {
            // Returned, not thrown: a throw here counts as a purchase in flight, and Steam settles those as delivered.
            logger.ListingsRefused(item.MarketHashName, e.Result);
            return new BuyResult(false, null, "Steam is busy and would not list sellers; it will be tried again.");
        }

        if (cheapest is not { } listing)
        {
            // Gone between the price check and here. Expected when polling, so it is a failed snipe and not a fault.
            logger.NothingListed(item.MarketHashName);
            return new BuyResult(false, null, "Nobody is selling one any more.");
        }

        if (requiredListingId is not null && !string.Equals(listing.Id, requiredListingId, StringComparison.Ordinal))
        {
            logger.ListingMoved(item.MarketHashName, requiredListingId, listing.Id);
            return new BuyResult(false, null, "That listing is no longer the cheapest one.");
        }

        if (listing.Mine)
        {
            return new BuyResult(false, null, "The cheapest listing is our own.");
        }

        // The cap is the engine's decision re-checked against what is actually on sale: the ladder moves between the
        // detect and the buy, and paying more than was decided is the one outcome worth refusing outright.
        var gross = SteamUnits.ToMajor(listing.Gross);
        if (gross > cap)
        {
            logger.PriceMoved(item.MarketHashName, gross, cap);
            return new BuyResult(false, null, $"The cheapest copy is {gross}, above the {cap} this buy allows.");
        }

        using var writing = selfHandled.Writing();
        var response = await market.BuyListingAsync(listing, confirmation: null, cancellationToken);
        if (response.NeedConfirmation && response.Confirmation?.ConfirmationId is { Length: > 0 } confirmationId)
        {
            response = await ConfirmAndRetryAsync(item, listing, confirmationId, cancellationToken);
        }

        if (response.WalletInfo is null)
        {
            return new BuyResult(false, null, response.Message ?? "Steam would not complete the purchase.");
        }

        logger.Sniped(item.MarketHashName, gross, listing.Id);
        return new BuyResult(true, listing.Id, null);
    }

    // Measured: a buylisting purchase needed no confirmation at all, unlike every buy order. Handled anyway, because
    // "needed none once" is not "never needs one" - and fail-closed still applies, so only the id Steam quoted back for
    // this very purchase is allowed through.
    private async Task<BuyListingResponse> ConfirmAndRetryAsync(
        ItemRef item, SteamListing listing, string confirmationId, CancellationToken cancellationToken)
    {
        selfHandled.Claim(confirmationId);
        try
        {
            if (await confirmations.FetchPendingAsync(cancellationToken) is not { } pending)
            {
                return new BuyListingResponse { Message = "Steam wants a confirmation for this purchase but would not list pending ones." };
            }

            if (pending.FirstOrDefault(c => string.Equals(c.Id, confirmationId, StringComparison.Ordinal)) is not { } conf)
            {
                return new BuyListingResponse { Message = $"Confirmation {confirmationId} is not in Steam's pending list." };
            }

            if (!await confirmations.ConfirmAsync(conf, cancellationToken))
            {
                return new BuyListingResponse { Message = "Steam rejected the confirmation for this purchase." };
            }

            logger.PurchaseConfirmed(item.MarketHashName, confirmationId);
            return await market.BuyListingAsync(listing, confirmationId, cancellationToken);
        }
        finally
        {
            selfHandled.Release(confirmationId);
        }
    }
}