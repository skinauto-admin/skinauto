namespace SkinAuto.Client.Domain.Trading;

// An inclusive rank range in a queue: when we're tied with others at the same price we occupy Low..High (Low == High
// when nothing shares our price).
public readonly record struct QueueRange(int Low, int High);

// Order-book math shared by the buy/sell pricing rules.
public static class OrderBook
{
    // Our rank in a bid ladder: one past the number of bids priced above ours (1 = the top bid). Null when the ladder
    // is empty. Order-independent.
    public static int? BidPosition(IReadOnlyList<BookLevel> bids, decimal ourBid) =>
        bids.Count == 0 ? null : 1 + bids.Count(b => b.Price > ourBid);

    // Our rank range in the sell queue (cheapest sells first). Everyone priced below us sits ahead; we're then tied with
    // the copies at our own price, so we span Low..High within that block. Null when the ladder is empty.
    public static QueueRange? AskRange(IReadOnlyList<BookLevel> asks, decimal ourAsk)
    {
        if (asks.Count == 0)
        {
            return null;
        }

        var below = asks.Where(a => a.Price < ourAsk).Sum(a => a.Quantity);
        var atOurPrice = asks.Where(a => a.Price == ourAsk).Sum(a => a.Quantity);
        return new QueueRange(below + 1, below + Math.Max(atOurPrice, 1));
    }

    // The best reachable level that is not our own resting order - whether or not it beats us. Being already best is
    // precisely when there is room to move toward the next trader and take the spread, so "we win, nothing to do" is
    // the wrong answer on either side: it parks an order at base with every rival far away and gives the spread up on
    // every fill. A level at our own price is ours only up to our own copies; beyond that others share it and it is a
    // rival again.
    internal static decimal? SelectRival(IReadOnlyList<BookLevel> reachableBestFirst, decimal? ourPrice, int ourCount)
    {
        if (reachableBestFirst.Count == 0)
        {
            return null;
        }

        var best = reachableBestFirst[0];
        if (ourPrice is not { } ours || best.Price != ours)
        {
            return best.Price;
        }

        // Our copies can be spread over several entries at our price - one per offer on a venue that lists them that way -
        // so our count has to be consumed across the whole run at that price, not measured against the first entry alone.
        // Comparing against the first entry only was safe while levels came in aggregated by price; with per-offer entries
        // it read our own second copy as a rival and undercut it.
        var mine = ourCount;
        var next = 0;
        while (next < reachableBestFirst.Count && reachableBestFirst[next].Price == ours && mine > 0)
        {
            // More copies resting here than we own, so the rest of this entry is somebody else tied with us.
            if (reachableBestFirst[next].Quantity > mine)
            {
                return ours;
            }

            mine -= reachableBestFirst[next].Quantity;
            next++;
        }

        return next < reachableBestFirst.Count ? reachableBestFirst[next].Price : null;
    }
}