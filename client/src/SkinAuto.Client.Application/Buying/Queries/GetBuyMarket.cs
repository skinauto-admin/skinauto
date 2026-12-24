using SkinAuto.Client.Application.Bot.Books;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Buying.Queries;

public sealed record BuyItemQuote(decimal? Price, decimal? Bid, decimal? MyBid, int? Position);

public sealed class GetBuyMarketHandler(
    IBuyItemStore watchItems,
    IOperatorRegistry operators,
    IBuyExecutionPolicy policy,
    SimulatedOrderBook simulated)
{
    public async Task<IReadOnlyDictionary<Guid, BuyItemQuote>> HandleAsync(CancellationToken cancellationToken = default)
    {
        var items = await watchItems.ListAsync(cancellationToken);
        var result = new Dictionary<Guid, BuyItemQuote>();

        foreach (var group in items.GroupBy(i => i.ToKey().Operator))
        {
            var op = operators.Get(group.Key);
            if (op is not IOperatorQuotes quoting)
            {
                continue;
            }

            IReadOnlyCollection<ItemRef> refs = [.. group.Select(i => i.ToRef())];
            IReadOnlyDictionary<string, Quote> quotes;
            try
            {
                quotes = await quoting.GetQuotesAsync(refs, cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                continue;
            }

            var orders = await MyOrdersAsync(op, refs, cancellationToken);

            foreach (var item in group)
            {
                var hasQuote = quotes.TryGetValue(item.MarketHashName, out var quote);
                var myBid = orders.TryGetValue(item.ToKey(), out var mine) ? mine : (decimal?)null;
                if (hasQuote || myBid != null)
                {
                    var position = myBid is { } bid ? await PositionAsync(quoting, item, bid, cancellationToken) : null;
                    result[item.Id] = new BuyItemQuote(quote?.Price, quote?.Bid, myBid, position);
                }
            }
        }

        return result;
    }

    // Our rank in the bid queue: one past the number of buy orders priced above ours (1 = the top bid). Null when the
    // ladder can't be read; the extra bid-ask call runs only for items we actually hold an order on.
    private static async Task<int?> PositionAsync(IOperatorQuotes quoting, BuyItem item, decimal myBid, CancellationToken cancellationToken)
    {
        try
        {
            var book = await quoting.GetBookAsync(item.ToRef(), cancellationToken);
            return OrderBook.BidPosition(book.Bids, myBid);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return null;
        }
    }

    private async Task<IReadOnlyDictionary<ItemKey, decimal>> MyOrdersAsync(IOperator op, IReadOnlyCollection<ItemRef> refs, CancellationToken cancellationToken)
    {
        if (policy.DryRun)
        {
            return simulated.Snapshot(op.Id);
        }

        var orders = new Dictionary<ItemKey, decimal>();
        if (op is not IOperatorBidding bidding)
        {
            return orders;
        }

        try
        {
            foreach (var order in await bidding.GetActiveOrdersAsync(refs, cancellationToken))
            {
                orders[ItemKey.For(op.Id, order.Item)] = order.Price;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return orders;
        }

        return orders;
    }
}