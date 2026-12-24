using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Bot.Books;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using System.Globalization;

namespace SkinAuto.Client.Application.Selling.Queries;

// Locked counts toward Owned: a copy you hold but cannot list yet is still a copy you hold, and hiding it is what made
// a waiting rule look like a broken one.
// BestBid is the highest standing buy order: a listing at or under it fills at once, which is the only fast sale on a book
// where other bots match any undercut within a pass.
public sealed record SellQuote(
    decimal? LowestAsk, decimal? MyAsk, int? Position, int? PositionEnd, int Owned, int Locked, long? ItemId, string? MarketUrl,
    decimal? BestBid);

public sealed class GetSellMarketHandler(
    ISellItemStore store, IOperatorRegistry operators, SellQueuePositions positions, ItemPresenter presenter, ILogger<GetSellMarketHandler> logger)
{
    public async Task<IReadOnlyDictionary<Guid, SellQuote>> HandleAsync(CancellationToken cancellationToken = default)
    {
        var items = await store.ListAsync(cancellationToken);
        var result = new Dictionary<Guid, SellQuote>();

        foreach (var group in items.GroupBy(i => i.ToKey().Operator))
        {
            var op = operators.Get(group.Key);
            if (op is not IOperatorQuotes quoting || op is not IOperatorSelling selling || op is not IOperatorInventory stock)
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
                // The catalog is only the fallback for a book that cannot be read; losing it must not blank every row.
                logger.SellCatalogReadFailed(group.Key, e);
                quotes = new Dictionary<string, Quote>();
            }

            IReadOnlyList<SaleListing> listings;
            IReadOnlyList<InventoryItem> inventory;
            try
            {
                listings = await selling.GetListingsAsync(refs, cancellationToken);
                inventory = await stock.GetInventoryAsync(refs, cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.SellMarketReadFailed(group.Key, e);
                continue;
            }

            var listed = listings
                .Where(l => l.Status == 1)
                .GroupBy(l => new ItemKey(group.Key, l.MarketHashName, l.OperatorRef))
                .ToDictionary(g => g.Key, g => (Cheapest: g.OrderBy(l => l.Price).First(), Count: g.Count()));
            var unlisted = inventory
                .Where(i => i.Sellable)
                .GroupBy(i => new ItemKey(group.Key, i.MarketHashName, i.OperatorRef))
                .ToDictionary(g => g.Key, g => g.Count());
            var locked = inventory
                .Where(i => i.Locked)
                .GroupBy(i => new ItemKey(group.Key, i.MarketHashName, i.OperatorRef))
                .ToDictionary(g => g.Key, g => g.Count());

            foreach (var item in group)
            {
                var key = item.ToKey();
                // The live book, not the bulk prices catalog: that catalog is a periodically regenerated snapshot and
                // lagged minutes behind the real ask ladder, so the number a user prices against - and the one the engine
                // itself uses via GetBookAsync - disagreed with it. Falls back to the catalog only when the book cannot be read:
                // a book read with no buy orders means none, and the catalog's stale bid would promise a sale that never fills.
                var catalog = quotes.GetValueOrDefault(item.MarketHashName);
                var book = await LiveBookAsync(quoting, item, cancellationToken);
                var lowestAsk = book?.Asks.Select(a => (decimal?)a.Price).Min() ?? catalog?.Price;
                var bestBid = book is null ? catalog?.Bid : book.Bids.Select(b => (decimal?)b.Price).Max();
                var hasListed = listed.TryGetValue(key, out var l);
                var myListing = hasListed ? l.Cheapest : null;
                var lockedCount = locked.GetValueOrDefault(key);
                var ownedCount = unlisted.GetValueOrDefault(key) + lockedCount + (hasListed ? l.Count : 0);
                // The market reports position 0, so use the rank the sell reconcile computed from the ask ladder.
                var range = myListing is not null ? positions.Get(key) : null;
                result[item.Id] = new SellQuote(lowestAsk, myListing?.Price, range?.Low, range?.High, ownedCount, lockedCount, myListing?.ItemId,
                    presenter.For(key.Operator, item.ToRef(), myListing?.ItemId.ToString(CultureInfo.InvariantCulture))?.MarketUrl,
                    bestBid);
            }
        }

        return result;
    }

    // The live ladder for this item, or null when it cannot be read. One book read per sell rule; the sell list is small and
    // the lowest ask is the number the user prices against, so paying for it is worth the accuracy.
    private static async Task<OrderBookSnapshot?> LiveBookAsync(IOperatorQuotes quoting, SellItem item, CancellationToken cancellationToken)
    {
        try
        {
            return await quoting.GetBookAsync(item.ToRef(), cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return null;
        }
    }
}