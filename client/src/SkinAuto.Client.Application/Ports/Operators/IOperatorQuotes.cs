using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Ports.Operators;

// Every price crossing this port is gross - what a buyer pays, which is also what the venue itself displays. One
// denomination on both sides of the ladder is what keeps DecideBid/DecideAsk venue-agnostic: DecideAsk undercuts asks
// and DecideBid outbids bids in the same units the user typed their BasePrice and MaxPrice in.
//
// Net matters to the user but is not a second denomination: it is what a sale pays out, derived from the gross price by
// the venue's own fee schedule, and belongs on screen beside a sell price rather than inside the pricing rules.
public interface IOperatorQuotes
{
    Task<OrderBookSnapshot> GetBookAsync(ItemRef item, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, Quote>> GetQuotesAsync(IReadOnlyCollection<ItemRef> items, CancellationToken cancellationToken = default);

    // Recent trade history, for the price hints shown when adding an item. Null when the venue has nothing on it.
    Task<ItemMarketInfo?> GetHistoryAsync(ItemRef item, CancellationToken cancellationToken = default);
}

// The two-sided ladder as the venue reports it. Distinct from OrderBook, which is the domain's static ladder math.
// AsksKnown separates "nobody is selling" from "the venue would not say", which an empty list cannot. The pricing
// rule reads no asks as permission to climb back to base, so a refused read has to be told apart from a bare ladder or
// a rate limit walks a competitive listing to the top of the book. Only the ask side carries this: bid-ask answers the
// bid ladder on its own, and a venue that failed one read of the two is still worth bidding on.
public sealed record OrderBookSnapshot(IReadOnlyList<BookLevel> Bids, IReadOnlyList<BookLevel> Asks, bool AsksKnown = true);

// A one-line summary of a venue's book: best ask and best bid, for the watch-list rows.
public sealed record Quote(decimal? Price, decimal? Bid);

public sealed record ItemMarketInfo(decimal? Min, decimal? Max, decimal? Average, IReadOnlyList<ItemSale> History);

public sealed record ItemSale(DateTimeOffset At, decimal Price);