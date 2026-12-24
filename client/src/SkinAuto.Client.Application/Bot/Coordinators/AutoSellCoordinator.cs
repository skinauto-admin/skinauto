using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Bot.Books;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Bot.Coordinators;

public sealed class AutoSellCoordinator(
    ISellItemStore sellItems,
    IOperatorRegistry operators,
    IPurchaseLogStore purchases,
    IBuyExecutionPolicy policy,
    IBotState botState,
    SimulatedSellBook simulated,
    LiveSellBook ledger,
    InventorySync inventory,
    SellQueuePositions positions,
    SeenListings seen,
    OperatorConfigs configs,
    AccountCurrencySync currencySync,
    ItemRefreshSchedule schedule,
    RepriceCooldown cooldown,
    TradeNotifier notifications,
    ILogger<AutoSellCoordinator> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        if (!botState.Current.Selling)
        {
            await CancelListingsAsync(cancellationToken);
            return;
        }

        var enabled = await sellItems.ListEnabledAsync(cancellationToken);
        foreach (var op in operators.All)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Auto-sell needs a ladder to price against as well as somewhere to list; a venue missing either sits out.
            if (op is not IOperatorSelling selling || op is not IOperatorQuotes quotes)
            {
                continue;
            }

            var items = enabled.Where(s => s.ToKey().Operator == op.Id).ToList();
            IReadOnlyList<ItemKey> tracked = policy.DryRun ? [] : [.. ledger.Entries().Where(k => k.Operator == op.Id)];
            if (items.Count == 0 && tracked.Count == 0)
            {
                await RecordPassedAsync(op.Id, cancellationToken);
                continue;
            }

            // After the "nothing to do" exit, so an idle venue costs no balance call.
            var config = await configs.ForAsync(op, cancellationToken);
            if (!config.Enabled || await currencySync.EnsureAsync(op, cancellationToken) is not { } currency)
            {
                continue;
            }

            try
            {
                await RunOperatorAsync(op.Id, op.Rules, selling, quotes, items, tracked, currency, config.PollInterval, cancellationToken);
                await RecordPassedAsync(op.Id, cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.SellOperatorFailed(op.Id, e);
                await RecordFailureAsync(op.Id, cancellationToken);
            }
        }
    }

    private async Task RunOperatorAsync(
        OperatorId id,
        OperatorRules rules,
        IOperatorSelling selling,
        IOperatorQuotes quotes,
        List<SellItem> enabled,
        IReadOnlyList<ItemKey> tracked,
        Currency currency,
        TimeSpan pollInterval,
        CancellationToken cancellationToken)
    {
        var dryRun = policy.DryRun;
        var now = DateTimeOffset.UtcNow;
        var items = enabled.Where(s => s.MatchesCurrency(currency)).ToList();

        // Everything we want plus everything we already listed, so a listing we have stopped wanting still comes back
        // and can be retired. Narrowing this to wanted items alone would strand listings forever.
        IReadOnlyCollection<ItemRef> inPlay = [.. enabled.Select(s => s.ToRef()).Concat(tracked.Select(k => k.ToRef()))];

        IReadOnlyList<SaleListing> listings = dryRun ? [] : await selling.GetListingsAsync(inPlay, cancellationToken);
        if (!dryRun)
        {
            await ApplySalesAsync(id, items, listings, now, cancellationToken);
        }

        var myAsk = MyListedPrices(id, listings, dryRun);
        var myCount = MyListedCounts(id, listings, dryRun, myAsk);

        await RemoveUnwantedListingsAsync(selling, items, currency, myAsk, tracked, dryRun, now, cancellationToken);

        if (items.Count == 0)
        {
            return;
        }

        if (!dryRun && !inventory.HasSynced(id))
        {
            await inventory.RefreshAsync(id, inPlay, cancellationToken);
        }

        var unlistedAssets = UnlistedAssets(id, dryRun ? [] : inventory.Cached(id));

        // Only what is due a fresh quote. Placed after the stale-listing sweep on purpose: narrowing that sweep would
        // read a merely not-due item as unwanted and pull its listing.
        var due = schedule.Due(RefreshPurpose.Sell, items, s => s.ToKey(), pollInterval);
        var logs = await Task.WhenAll(due.Select(item =>
            ReconcileListingAsync(selling, quotes, rules, item, myAsk, myCount, unlistedAssets, dryRun, now, cancellationToken)));
        await FlushAsync(logs.SelectMany(x => x), cancellationToken);

        if (!dryRun)
        {
            await inventory.RefreshAsync(id, inPlay, cancellationToken);
        }
    }

    private async Task FlushAsync(IEnumerable<PurchaseLog> logs, CancellationToken cancellationToken)
    {
        foreach (var log in logs)
        {
            await purchases.AddAsync(log, cancellationToken);
        }
    }

    // One row per transition, never per tick. Shared state with the buy sweep on purpose: the user cares whether the
    // venue is reachable, not which of the two loops noticed first.
    private async Task RecordFailureAsync(OperatorId venue, CancellationToken cancellationToken)
    {
        if (botState.ReportVenueFailed(venue))
        {
            // Same reason as the bid pass: a raw exception message in the user's activity log explains nothing and alarms.
            // The detail stays in the technical log, with its stack.
            await purchases.AddAsync(
                PurchaseLog.CreateVenueFailing(venue, "This market's last pass did not finish. Trying again.", DateTimeOffset.UtcNow),
                cancellationToken);
        }
    }

    private async Task RecordPassedAsync(OperatorId venue, CancellationToken cancellationToken)
    {
        if (botState.ReportVenuePassed(venue))
        {
            await purchases.AddAsync(PurchaseLog.CreateVenueRecovered(venue, DateTimeOffset.UtcNow), cancellationToken);
        }
    }

    // Our current live listing price per item (status 1 = actively listed), or the dry-run simulation.
    private IReadOnlyDictionary<ItemKey, decimal> MyListedPrices(OperatorId id, IReadOnlyList<SaleListing> listings, bool dryRun) =>
        dryRun
            ? simulated.Snapshot(id)
            : listings.Where(l => l.Status == 1)
                .GroupBy(l => new ItemKey(id, l.MarketHashName, l.OperatorRef))
                .ToDictionary(g => g.Key, g => g.Min(l => l.Price));

    private static Dictionary<ItemKey, int> MyListedCounts(OperatorId id, IReadOnlyList<SaleListing> listings, bool dryRun, IReadOnlyDictionary<ItemKey, decimal> myAsk) =>
        dryRun
            ? myAsk.Keys.ToDictionary(k => k, _ => 1)
            : listings.Where(l => l.Status == 1)
                .GroupBy(l => new ItemKey(id, l.MarketHashName, l.OperatorRef))
                .ToDictionary(g => g.Key, g => g.Count());

    private static Dictionary<ItemKey, List<long>> UnlistedAssets(OperatorId id, IReadOnlyList<InventoryItem> inventory) =>
        inventory
            // Skipping a locked copy here is what makes the sell rule wait for the lock instead of erroring: listing one
            // would just be rejected.
            .Where(i => i.Sellable)
            .GroupBy(i => new ItemKey(id, i.MarketHashName, i.OperatorRef))
            .ToDictionary(g => g.Key, g => g.Select(i => i.AssetId).ToList());

    // Remove listings no longer wanted (item disabled/removed/exhausted). Union the ledger so a listing we placed is
    // still removed even if the items feed doesn't return it this cycle.
    private async Task RemoveUnwantedListingsAsync(IOperatorSelling selling, List<SellItem> items, Currency currency, IReadOnlyDictionary<ItemKey, decimal> myAsk, IReadOnlyList<ItemKey> tracked, bool dryRun, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var wanted = items.Select(s => s.ToKey()).ToHashSet();
        var placed = dryRun ? myAsk.Keys : myAsk.Keys.Concat(tracked);
        var stale = placed.Distinct().Where(k => !wanted.Contains(k)).ToList();

        var logs = await Task.WhenAll(stale.Select(key => RemoveListingAsync(selling, key, currency, myAsk, dryRun, now, cancellationToken)));
        await FlushAsync(logs, cancellationToken);
    }

    private async Task<PurchaseLog> RemoveListingAsync(IOperatorSelling selling, ItemKey key, Currency currency, IReadOnlyDictionary<ItemKey, decimal> myAsk, bool dryRun, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var removedPrice = myAsk.TryGetValue(key, out var p) ? p : ledger.Get(key)?.Price ?? 0m;
        if (dryRun)
        {
            simulated.Remove(key);
        }
        else
        {
            await selling.RemoveAsync(key.ToRef(), cancellationToken);
            ledger.Remove(key);
            positions.Remove(key);
        }

        logger.SaleRemoved(key.Operator, key.MarketHashName);
        return PurchaseLog.CreateSaleRemoved(key, removedPrice, currency, now);
    }

    private async Task<IReadOnlyList<PurchaseLog>> ReconcileListingAsync(
        IOperatorSelling selling,
        IOperatorQuotes quotes,
        OperatorRules rules,
        SellItem item,
        IReadOnlyDictionary<ItemKey, decimal> myAsk,
        IReadOnlyDictionary<ItemKey, int> myCount,
        IReadOnlyDictionary<ItemKey, List<long>> unlistedAssets,
        bool dryRun,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var key = item.ToKey();
        var currentAsk = myAsk.TryGetValue(key, out var cp) ? cp : (decimal?)null;
        var listed = myCount.TryGetValue(key, out var lc) ? lc : 0;
        var book = await quotes.GetBookAsync(item.ToRef(), cancellationToken);
        if (!book.AsksKnown)
        {
            // Not marked quoted, so the item comes straight back in the next sweep. Pricing against an ask side the
            // venue would not show is the same as pricing against an empty one, which reads as "no rival".
            logger.AskBookUnreadable(key.Operator, item.MarketHashName);
            return [];
        }

        schedule.MarkQuoted(RefreshPurpose.Sell, key);
        var decision = item.DecideAsk(book.Asks, rules, currentAsk, listed);
        logger.AskDecided(key.Operator, key.MarketHashName, currentAsk, listed, item.Undercut,
            string.Join(", ", book.Asks.OrderBy(a => a.Price).Take(5).Select(a => $"{a.Price}x{a.Quantity}")),
            item.RivalAsk(book.Asks, rules, currentAsk, listed), decision.Action, decision.Price);

        if (currentAsk is { } ourAsk && OrderBook.AskRange(book.Asks, ourAsk) is { } range)
        {
            positions.Set(key, range);
        }
        else
        {
            positions.Remove(key);
        }

        if (dryRun)
        {
            if (decision.Action != AskAction.Place)
            {
                return [];
            }

            simulated.Set(key, decision.Price);
            logger.SaleListed(key.Operator, item.MarketHashName, decision.Price, item.Quantity);
            return [PurchaseLog.CreateSaleListed(key, decision.Price, item.Currency, now)];
        }

        // The price to use: the new target when repricing, else our current ask (to list extra copies while holding).
        if ((decision.Action == AskAction.Place ? decision.Price : currentAsk) is not { } askPrice)
        {
            return [];
        }

        var logs = new List<PurchaseLog>();

        // What the listings are actually at once this cycle is done - which is not the asked-for price when the move was
        // held or refused. Settled before any new copy goes on the ladder, so the new ones join the old at one price:
        // listing them at the target while the cooldown holds the rest back is the very thing the cooldown is for.
        var settledPrice = askPrice;

        if (listed > 0 && decision.Action == AskAction.Place)
        {
            if (!cooldown.ShouldReprice(key))
            {
                // Too soon after the last write for the venue's ladder to be trustworthy about our own price. Holding is
                // right even though the decision says move: inside that window the thing we would be moving away from is
                // usually our own previous listing. See RepriceCooldown.
                logger.RepriceTooSoon(key.Operator, item.MarketHashName, currentAsk, askPrice);
                settledPrice = currentAsk ?? askPrice;
            }
            // A refused reprice leaves the listing where it was, so the ledger has to keep saying so. Recording the
            // price we asked for instead is what made a single refusal permanent: the next cycle compared the book
            // against a price we were never at, found nothing to do, and the listing sat above the whole ladder for as
            // long as the bot ran. Left unchanged, the very next cycle re-decides and tries again.
            else if (!await selling.RepriceAsync(item.ToRef(), askPrice, cancellationToken))
            {
                logger.SaleRepriceRefused(key.Operator, item.MarketHashName, currentAsk, askPrice);
                settledPrice = currentAsk ?? askPrice;
            }
            else
            {
                logs.Add(PurchaseLog.CreateSaleRepriced(key, askPrice, item.Currency, now));
                logger.SaleRepriced(key.Operator, item.MarketHashName, askPrice);
            }
        }

        var unlisted = unlistedAssets.TryGetValue(key, out var assets) ? assets : [];
        var toList = item.CopiesToList(listed, unlisted.Count);
        if (toList > 0)
        {
            await selling.ListAsync([.. unlisted.Take(toList).Select(a => new SaleAdd(a, settledPrice, key.OperatorRef))], cancellationToken);
            logs.Add(PurchaseLog.CreateSaleListed(key, settledPrice, item.Currency, now));
            logger.SaleListed(key.Operator, item.MarketHashName, settledPrice, toList);
        }

        // Unconditional: the held and refused paths used to return early, losing the count of the copies just listed and
        // leaving the stale-listing sweep working from a total short by that many.
        ledger.Set(key, settledPrice, listed + toList);
        return logs;
    }

    /// False when a venue refused or could not be reached, so its resting trades may still be up.
    public async Task<bool> CancelListingsAsync(CancellationToken cancellationToken = default)
    {
        if (policy.DryRun)
        {
            simulated.Clear();
            // Dry run toggles mid-session in debug builds, so live trades placed before it may still be resting.
            return ledger.Entries().Count == 0;
        }

        var now = DateTimeOffset.UtcNow;
        var cleared = true;
        foreach (var group in ledger.Entries().GroupBy(k => k.Operator))
        {
            try
            {
                var selling = (IOperatorSelling)operators.Get(group.Key);
                var count = await selling.RemoveAllAsync([.. group.Select(k => k.ToRef())], cancellationToken);
                logger.SalesCleared(group.Key, count);
                if (count > 0)
                {
                    await purchases.AddAsync(PurchaseLog.CreateSalesCleared(group.Key, count, now), cancellationToken);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.SellOperatorFailed(group.Key, e);
                cleared = false;
            }
        }

        ledger.Clear();
        positions.Clear();
        cooldown.Clear();

        return cleared;
    }

    private async Task ApplySalesAsync(OperatorId id, List<SellItem> items, IReadOnlyList<SaleListing> listings, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var listed in listings.Where(l => l.Status == 1))
        {
            seen.Add(id, listed.ItemId);
        }

        foreach (var sold in listings.Where(l => l.Status >= 2))
        {
            var key = new ItemKey(id, sold.MarketHashName, sold.OperatorRef);
            var item = items.FirstOrDefault(s => s.ToKey() == key && s.OwnsSale(sold.SoldAt ?? now));
            if (item == null
                || (sold.HandedOver && sold.SoldAt is null && !seen.Contains(id, sold.ItemId))
                || await purchases.HasFillAsync(id, sold.ItemId, cancellationToken))
            {
                continue;
            }

            await purchases.AddAsync(PurchaseLog.CreateSold(key, sold.Price, item.Currency, sold.ItemId, now), cancellationToken);
            await notifications.SoldAsync(id, sold.MarketHashName, sold.Price, cancellationToken);
            item.RecordSale();
            await sellItems.UpdateAsync(item, cancellationToken);
            ledger.Decrement(key);
            logger.SaleRecorded(id, sold.MarketHashName, sold.Price, item.Quantity);
        }
    }
}