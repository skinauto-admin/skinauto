using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Ports.Operators;

// Resting buy orders: a bid that sits on the venue's book and fills server-side whether anything is watching or not.
// Split from IOperatorBuying because a venue can do this and not buy-now - Steam's buy orders arrived a slice before
// its snipe - and a coordinator that asked for both would be handed a venue that can only serve one.
public interface IOperatorBidding
{
    Task PlaceOrderAsync(ItemRef item, decimal price, int count, CancellationToken cancellationToken = default);

    Task CancelOrderAsync(ItemRef item, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RestingOrder>> GetActiveOrdersAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OrderFill>> GetFillsAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default);

    Task<int> CancelAllOrdersAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default);

    // How a fill is taken delivery of, by the venue's item id: the buy-order counterpart of IOperatorBuying.GetPurchaseAsync.
    // Null while the venue does not know the fill yet.
    Task<BuyInfo?> GetFillDeliveryAsync(ItemRef item, long itemId, CancellationToken cancellationToken = default);
}

// Carries the ref rather than a bare hash so two sub-venues quoting the same market_hash_name stay distinct once the
// operator merges them.
public sealed record RestingOrder(ItemRef Item, decimal Price);

public sealed record OrderFill(string MarketHashName, long ItemId, decimal Price, DateTimeOffset? ExecutedAt, string? OperatorRef = null);