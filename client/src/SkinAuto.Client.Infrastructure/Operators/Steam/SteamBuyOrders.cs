using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// Resting buy orders on the Steam Community Market. Steam's primary buy path: one order sits on the book and fills
// server-side whether anything is watching or not, which is why the Steam Market probes do not poll for a snipe here.
//
// Two Steam-specific facts shape everything below. Every buy order needs a mobile confirmation - measured, not "may" -
// and Steam ships that demand as HTTP 406 with the confirmation id in the body. And a cancel is addressed by
// buy_orderid, which only the account-wide mylistings read knows, so that read is shared rather than repeated.
internal sealed class SteamBuyOrders(
    SteamMarketClient market,
    ISteamConfirmations confirmations,
    SelfHandledConfirmations selfHandled,
    ILogger<SteamBuyOrders> logger)
{
    public async Task PlaceOrderAsync(ItemRef item, decimal price, int count, CancellationToken cancellationToken)
    {
        var appId = SteamApps.Require(item.OperatorRef);

        // The wallet, not the cache: it states the tick, and a cache that has not been filled yet would quietly fall
        // back to hundredths - which on a whole-unit currency is every order rejected.
        var wallet = await market.GetWalletAsync(cancellationToken)
            ?? throw new InvalidOperationException("Steam did not return a wallet, so a buy order cannot be priced.");

        var unit = Tick(price, wallet);
        if (unit <= 0)
        {
            logger.OrderPriceBelowTick(item.MarketHashName, price);
            return;
        }

        using var writing = selfHandled.Writing();
        var result = await market.CreateBuyOrderAsync(appId, item.MarketHashName, unit, count, confirmation: null, cancellationToken);
        if (result.NeedConfirmation && result.Confirmation?.ConfirmationId is { Length: > 0 } confirmationId)
        {
            result = await ConfirmAndRetryAsync(appId, item, unit, count, confirmationId, cancellationToken);
        }

        if (result.Success != 1 || result.BuyOrderId is not { Length: > 0 } orderId)
        {
            throw new InvalidOperationException(
                $"Steam refused a buy order for '{item.MarketHashName}': {result.Message ?? $"success={result.Success}"}.");
        }

        logger.OrderPlaced(item.MarketHashName, SteamUnits.ToMajor(unit), count, orderId);
        market.ForgetListings();
    }

    public async Task CancelOrderAsync(ItemRef item, CancellationToken cancellationToken)
    {
        var appId = SteamApps.Require(item.OperatorRef);
        foreach (var order in await market.GetBuyOrdersAsync(cancellationToken))
        {
            if (order.AppId == appId && string.Equals(order.HashName, item.MarketHashName, StringComparison.Ordinal)
                && order.BuyOrderId is { Length: > 0 } id)
            {
                await CancelAsync(id, item.MarketHashName, cancellationToken);
            }
        }
    }

    public async Task<IReadOnlyList<RestingOrder>> GetActiveOrdersAsync(
        IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken)
    {
        // One request covers every item, so inPlay narrows the answer rather than driving the calls.
        var wanted = inPlay.Select(i => (SteamApps.Require(i.OperatorRef), i.MarketHashName)).ToHashSet();
        var orders = new List<RestingOrder>();
        foreach (var order in await market.GetBuyOrdersAsync(cancellationToken))
        {
            if (order.HashName is { Length: > 0 } name
                && wanted.Contains((order.AppId, name))
                && Minor(order.Price) is { } price)
            {
                orders.Add(new RestingOrder(new ItemRef(name, null, SteamApps.Ref(order.AppId)), SteamUnits.ToMajor(price)));
            }
        }

        return orders;
    }

    public async Task<int> CancelAllOrdersAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken)
    {
        var wanted = inPlay.Select(i => (SteamApps.Require(i.OperatorRef), i.MarketHashName)).ToHashSet();
        var cleared = 0;
        foreach (var order in await market.GetBuyOrdersAsync(cancellationToken))
        {
            if (order.HashName is { Length: > 0 } name
                && wanted.Contains((order.AppId, name))
                && order.BuyOrderId is { Length: > 0 } id
                && await CancelAsync(id, name, cancellationToken))
            {
                cleared++;
            }
        }

        return cleared;
    }

    // Steam's history does not say "this was a buy order filling" - a purchase is a purchase however it was made, which
    // is also what the coordinator wants, since it dedupes on the item id either way.
    public async Task<IReadOnlyList<OrderFill>> GetFillsAsync(
        IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken)
    {
        var wanted = inPlay.Select(i => (SteamApps.Require(i.OperatorRef), i.MarketHashName)).ToHashSet();
        var fills = new List<OrderFill>();
        foreach (var purchase in await market.GetPurchasesAsync(cancellationToken))
        {
            if (wanted.Contains((purchase.AppId, purchase.MarketHashName)))
            {
                fills.Add(new OrderFill(
                    purchase.MarketHashName, purchase.ItemId, purchase.Gross, purchase.OccurredAt, SteamApps.Ref(purchase.AppId)));
            }
        }

        return fills;
    }

    // The confirmation is ours by construction - Steam handed the id back in the response to this very POST - so
    // confirming it needs no matching heuristic. The retry re-posts the identical body with the id, which is what
    // Steam's own client does and the only thing that actually creates the order.
    private async Task<CreateBuyOrderResponse> ConfirmAndRetryAsync(
        int appId, ItemRef item, long unit, int count, string confirmationId, CancellationToken cancellationToken)
    {
        selfHandled.Claim(confirmationId);
        try
        {
            if (await confirmations.FetchPendingAsync(cancellationToken) is not { } pending)
            {
                throw new InvalidOperationException(
                    $"Steam wants a confirmation for the '{item.MarketHashName}' buy order but would not list pending confirmations.");
            }

            // Fail closed: no confirmation is allowed unless its id is the one Steam just quoted us. An id we cannot
            // find is left for the user rather than approximated.
            var conf = pending.FirstOrDefault(c => string.Equals(c.Id, confirmationId, StringComparison.Ordinal))
                ?? throw new InvalidOperationException(
                    $"Confirmation {confirmationId} for the '{item.MarketHashName}' buy order is not in Steam's pending list.");

            if (!await confirmations.ConfirmAsync(conf, cancellationToken))
            {
                throw new InvalidOperationException($"Steam rejected the confirmation for the '{item.MarketHashName}' buy order.");
            }

            logger.OrderConfirmed(item.MarketHashName, confirmationId);
            return await market.CreateBuyOrderAsync(appId, item.MarketHashName, unit, count, confirmationId, cancellationToken);
        }
        finally
        {
            selfHandled.Release(confirmationId);
        }
    }

    private async Task<bool> CancelAsync(string orderId, string marketHashName, CancellationToken cancellationToken)
    {
        var cancelled = await market.CancelBuyOrderAsync(orderId, cancellationToken);
        logger.OrderCancelled(marketHashName, orderId, cancelled);
        market.ForgetListings();
        return cancelled;
    }

    // Steam rejects a price that is not a whole multiple of the wallet's increment - 1.00 on a UAH wallet, where a bid of
    // 224.50 is simply refused. Rounded down, always: rounding a bid up would pay more than the engine decided to.
    private static long Tick(decimal price, SteamWallet wallet)
    {
        var increment = Math.Max(1, wallet.IncrementMinor);
        return SteamUnits.ToMinor(price) / increment * increment;
    }

    private static long? Minor(string? price) =>
        long.TryParse(price, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
}