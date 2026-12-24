using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Ports.Operators;

// Buying a copy that is already on sale, now, at its asking price - the snipe path. Resting bids are IOperatorBidding.
public interface IOperatorBuying
{
    // reference is the caller's correlation token, echoed back by the venue so settlement can be polled later. The
    // adapter must not invent one: the activity log stores it and the reconciler looks the purchase up by it.
    Task<BuyResult> BuyAsync(ItemRef item, decimal maxPrice, string reference, CancellationToken cancellationToken = default);

    // Buys one named offer at its own price, for venues where a variant can only be addressed by its listing id.
    Task<BuyResult> BuyOfferAsync(ItemRef item, string offerId, decimal price, string reference, CancellationToken cancellationToken = default);

    // The cheapest offer currently on sale, which is what the snipe path prices against. Null when nothing is listed.
    Task<CheapestOffer?> GetCheapestAsync(ItemRef item, CancellationToken cancellationToken = default);

    // Settlement is asynchronous, so progress is polled by the reference the buy was made with.
    Task<BuyInfo?> GetPurchaseAsync(ItemRef item, string reference, CancellationToken cancellationToken = default);
}

// OfferId is set only where the venue can address a single copy; without one a buy targets the cheapest under a cap.
public sealed record CheapestOffer(decimal Price, string? OfferId);

public sealed record BuyResult(bool Success, string? Id, string? Error);

// TradeOfferId and AssetId are what a purchase arrives as: the seller's Steam offer once it is sent, and the exact copy it
// hands over. Null until the venue knows them, and on venues where delivery is not an offer at all.
public sealed record BuyInfo(string Stage, decimal? Paid, string? TradeOfferId = null, long? AssetId = null)
{
    // The seller has sent and the offer waits for us. Measured live 2026-10-03, market.com keeps stage 1 after the send and
    // only fills in trade_id - its docs' stage 2 (ITEM_GIVEN) never appeared - so a real id at either stage counts. "0" is
    // its placeholder for an offer that does not exist yet.
    public bool AwaitsAcceptance => Stage is "1" or "2" && TradeOfferId is { Length: > 0 } and not "0";
}