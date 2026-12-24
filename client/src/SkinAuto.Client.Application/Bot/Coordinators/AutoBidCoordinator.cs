using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Bot.Books;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Bot.Coordinators;

public sealed class AutoBidCoordinator(
    IBuyItemStore watchItems,
    IOperatorRegistry operators,
    IPurchaseLogStore purchases,
    IBuyExecutionPolicy policy,
    IBotState botState,
    SimulatedOrderBook simulated,
    LiveOrderBook ledger,
    OperatorConfigs configs,
    AccountCurrencySync currencySync,
    ItemRefreshSchedule schedule,
    TradeNotifier notifications,
    ILogger<AutoBidCoordinator> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        if (!botState.Current.Buying)
        {
            await CancelOrdersAsync(cancellationToken);
            return;
        }

        var enabled = await watchItems.ListEnabledAsync(cancellationToken);
        foreach (var op in operators.All)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Auto-bid needs both: a book to price against and resting orders to place. A venue missing either sits this out.
            if (op is not IOperatorBidding bidding || op is not IOperatorQuotes quotes)
            {
                continue;
            }

            var items = enabled.Where(w => w.ToKey().Operator == op.Id).ToList();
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
                await RunOperatorAsync(op, bidding, quotes, items, tracked, currency, config.PollInterval, cancellationToken);
                await RecordPassedAsync(op.Id, cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // A venue failing (rate-limit hiccup, bad payload) must not stop the others; retried next cycle. But it is
                // said out loud: the card reads healthy otherwise, and a bot quietly reaching nothing looks like a bot
                // with nothing to do.
                logger.OperatorFailed(op.Id, e);
                await RecordFailureAsync(op.Id, cancellationToken);
            }
        }
    }

    private async Task RunOperatorAsync(
        IOperator op,
        IOperatorBidding bidding,
        IOperatorQuotes quotes,
        List<BuyItem> enabled,
        IReadOnlyList<ItemKey> tracked,
        Currency currency,
        TimeSpan pollInterval,
        CancellationToken cancellationToken)
    {
        var dryRun = policy.DryRun;
        var now = DateTimeOffset.UtcNow;

        // Selects which of the venue's sub-domains to poll: what we want, plus anything we already placed there.
        IReadOnlyCollection<ItemRef> inPlay = [.. enabled.Select(w => w.ToRef()).Concat(tracked.Select(k => k.ToRef()))];

        if (!dryRun)
        {
            await ApplyFillsAsync(op.Id, bidding, enabled, inPlay, cancellationToken);
        }

        var enabledOrders = enabled
            .Where(w => w.MatchesCurrency(currency))
            .GroupBy(w => w.ToKey())
            .Select(BuyItem.SelectActive)
            .OfType<BuyItem>()
            .ToList();

        var activeOrders = dryRun ? simulated.Snapshot(op.Id) : await RestingOrdersAsync(op.Id, bidding, inPlay, cancellationToken);

        // Remove orders no longer wanted (item disabled/removed/exhausted). Union the ledger with get-orders so an order
        // we placed still gets cancelled even if get-orders (page 0) doesn't return it that cycle.
        var wanted = enabledOrders.Select(w => w.ToKey()).ToHashSet();
        var placed = dryRun ? activeOrders.Keys : activeOrders.Keys.Concat(tracked);
        var stale = placed.Distinct().Where(k => !wanted.Contains(k)).ToList();

        var removalLogs = await Task.WhenAll(stale.Select(key => RemoveOrderAsync(bidding, key, currency, activeOrders, dryRun, now, cancellationToken)));
        await FlushAsync(removalLogs, cancellationToken);

        // Only what is due a fresh quote, and only after the stale-order sweep above: narrowing that sweep would read a
        // merely not-due item as unwanted and cancel its order. The workers tick at the shortest interval in play, so
        // this is what stops a 10-second venue dragging a 20-second one along with it.
        var due = schedule.Due(RefreshPurpose.Bid, enabledOrders, w => w.ToKey(), pollInterval);
        if (due.Count == 0)
        {
            return;
        }

        // A venue without a balance capability leaves the wallet unknown, which EffectiveCeiling reads as zero — an
        // uncapped item then bids nothing rather than bidding blind.
        decimal? wallet = due.Any(w => !w.Capped) && op is IOperatorAccount account
            ? (await account.GetBalanceAsync(cancellationToken)).Amount
            : null;

        var orderLogs = await Task.WhenAll(due.Select(w => IsolatedAsync(op.Id, w,
            () => ProcessOrderAsync(bidding, quotes, op.Rules, w, activeOrders, wallet, dryRun, now, cancellationToken))));
        await FlushAsync(orderLogs.SelectMany(x => x), cancellationToken);
    }

    // One item the venue will always refuse - a price under its floor, a name it has delisted - must not take the rest of
    // the pass with it. Task.WhenAll surfaces the first exception and every sibling's logs are then dropped unflushed, so a
    // single bad row silently stopped this venue bidding at all, every cycle.
    private async Task<IReadOnlyList<PurchaseLog>> IsolatedAsync(
        OperatorId id, BuyItem item, Func<Task<IReadOnlyList<PurchaseLog>>> work)
    {
        try
        {
            return await work();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.ItemFailed(id, item.MarketHashName, e);
            return [];
        }
    }

    private static async Task<IReadOnlyDictionary<ItemKey, decimal>> RestingOrdersAsync(
        OperatorId id,
        IOperatorBidding bidding,
        IReadOnlyCollection<ItemRef> inPlay,
        CancellationToken cancellationToken)
    {
        var orders = new Dictionary<ItemKey, decimal>();
        foreach (var order in await bidding.GetActiveOrdersAsync(inPlay, cancellationToken))
        {
            orders[ItemKey.For(id, order.Item)] = order.Price;
        }

        return orders;
    }

    private async Task<PurchaseLog> RemoveOrderAsync(IOperatorBidding bidding, ItemKey key, Currency currency, IReadOnlyDictionary<ItemKey, decimal> activeOrders, bool dryRun, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var removedPrice = activeOrders.TryGetValue(key, out var p) ? p : ledger.Get(key)?.Price ?? 0m;
        if (dryRun)
        {
            simulated.Remove(key);
        }
        else
        {
            await bidding.CancelOrderAsync(key.ToRef(), cancellationToken);
            ledger.Remove(key);
        }

        logger.OrderRemoved(key.Operator, key.MarketHashName);
        return PurchaseLog.CreateOrderRemoved(key, removedPrice, currency, now);
    }

    private async Task<IReadOnlyList<PurchaseLog>> ProcessOrderAsync(IOperatorBidding bidding, IOperatorQuotes quotes, OperatorRules rules, BuyItem winner, IReadOnlyDictionary<ItemKey, decimal> activeOrders, decimal? wallet, bool dryRun, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var key = winner.ToKey();
        var book = await quotes.GetBookAsync(winner.ToRef(), cancellationToken);
        schedule.MarkQuoted(RefreshPurpose.Bid, key);
        var current = activeOrders.TryGetValue(key, out var order) ? order : (decimal?)null;
        var decision = winner.DecideBid(book.Bids, wallet, current, rules);

        if (dryRun)
        {
            if (decision.Action != BidAction.Place)
            {
                return [];
            }

            simulated.Set(key, decision.Price);
            logger.DryRunBid(key.Operator, winner.MarketHashName, decision.Price);
            return [PurchaseLog.CreateBid(key, decision.Price, winner.Currency, now, dryRun: true)];
        }

        if ((decision.Action == BidAction.Place ? decision.Price : current) is not { } target)
        {
            return [];
        }

        var tracked = ledger.Get(key);
        var countChanged = tracked is { } t && t.Count != winner.Quantity;
        var reissue = current is null
            || decision.Action == BidAction.Place
            || tracked is null
            || countChanged;
        if (!reissue)
        {
            return [];
        }

        // set-order only takes effect when the price differs; a quantity-only change at the same price is a no-op,
        // so delete the resting order first and recreate it with the new count.
        if (current is not null && countChanged && decision.Action != BidAction.Place)
        {
            await bidding.CancelOrderAsync(winner.ToRef(), cancellationToken);
        }

        await bidding.PlaceOrderAsync(winner.ToRef(), target, winner.Quantity, cancellationToken);
        ledger.Set(key, target, winner.Quantity);
        logger.OrderPlaced(key.Operator, winner.MarketHashName, target, winner.Quantity);
        return [PurchaseLog.CreateBid(key, target, winner.Currency, now, dryRun: false)];
    }

    // Best effort, and deliberately silent to the caller: these rows are the user's history, and nothing reads them back to
    // decide anything. Letting a failed history write out of here aborted the pass that had just placed an order - the money
    // operation succeeded and the venue was reported as failing because its bookkeeping lost a race for SQLite's writer.
    private async Task FlushAsync(IEnumerable<PurchaseLog> logs, CancellationToken cancellationToken)
    {
        foreach (var log in logs)
        {
            try
            {
                await purchases.AddAsync(log, cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.HistoryNotSaved(log.MarketHashName ?? "unknown", e);
            }
        }
    }

    // One row per transition, never per tick: a venue down for an hour is one line in the log, not three hundred.
    private async Task RecordFailureAsync(OperatorId venue, CancellationToken cancellationToken)
    {
        if (botState.ReportVenueFailed(venue))
        {
            // The activity log is the user's record of trading, not a crash report: "An error occurred while saving the
            // entity changes" tells them nothing and reads like their money is involved. The exception itself is already in
            // the technical log via OperatorFailed, with its stack, which is where a diagnosis belongs.
            //
            // Guarded because this write is triggered by a failure that is often itself a write failure: a database busy
            // enough to lose one race reliably loses the next, and recording the loss must not raise a second exception on
            // top of the first.
            try
            {
                await purchases.AddAsync(
                    PurchaseLog.CreateVenueFailing(venue, "This market's last pass did not finish. Trying again.", DateTimeOffset.UtcNow),
                    cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.HistoryNotSaved(venue.ToString(), e);
            }
        }
    }

    private async Task RecordPassedAsync(OperatorId venue, CancellationToken cancellationToken)
    {
        if (botState.ReportVenuePassed(venue))
        {
            await purchases.AddAsync(PurchaseLog.CreateVenueRecovered(venue, DateTimeOffset.UtcNow), cancellationToken);
        }
    }

    /// False when a venue refused or could not be reached, so its resting trades may still be up.
    public async Task<bool> CancelOrdersAsync(CancellationToken cancellationToken = default)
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
                var bidding = (IOperatorBidding)operators.Get(group.Key);
                var count = await bidding.CancelAllOrdersAsync([.. group.Select(k => k.ToRef())], cancellationToken);
                logger.OrdersCleared(group.Key, count);
                if (count > 0)
                {
                    await purchases.AddAsync(PurchaseLog.CreateOrdersCleared(group.Key, count, now), cancellationToken);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.OperatorFailed(group.Key, e);
                cleared = false;
            }
        }

        ledger.Clear();

        return cleared;
    }

    private async Task ApplyFillsAsync(OperatorId id, IOperatorBidding bidding, List<BuyItem> enabled, IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken)
    {
        var fills = await bidding.GetFillsAsync(inPlay, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        foreach (var fill in fills)
        {
            if (fill.ExecutedAt is not { } executed)
            {
                continue;
            }

            var key = new ItemKey(id, fill.MarketHashName, fill.OperatorRef);
            var item = enabled.FirstOrDefault(w => w.ToKey() == key && w.OwnsFill(executed));
            if (item == null)
            {
                continue;
            }

            if (await purchases.HasFillAsync(id, fill.ItemId, cancellationToken))
            {
                continue;
            }

            await purchases.AddAsync(PurchaseLog.CreateFill(key, fill.Price, item.Currency, fill.ItemId, now), cancellationToken);
            item.RecordFill();
            await watchItems.UpdateAsync(item, cancellationToken);
            ledger.Decrement(key);
            logger.FillRecorded(id, fill.MarketHashName, fill.Price, item.Quantity);
            await notifications.PurchasedAsync(id, fill.MarketHashName, fill.Price, cancellationToken);
        }
    }
}