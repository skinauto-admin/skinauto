using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Ports.Operators;

public interface IOperatorSelling
{
    Task<IReadOnlyList<SaleListing>> GetListingsAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default);

    Task ListAsync(IReadOnlyList<SaleAdd> items, CancellationToken cancellationToken = default);

    // A venue without a reprice primitive implements this as cancel-then-relist; callers never need to know. False means
    // the venue refused and the listing is still at its old price - TM rate-limits repricing and says so per item, and a
    // caller that assumed success went on to hold a price the market never accepted.
    Task<bool> RepriceAsync(ItemRef item, decimal price, CancellationToken cancellationToken = default);

    Task RemoveAsync(ItemRef item, CancellationToken cancellationToken = default);

    // Returns how many listings it actually retired, which is what the activity log records.
    Task<int> RemoveAllAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default);
}

// OperatorRef routes a row back to the sub-venue it came from, so account-level calls need no game. SoldAt is set where the
// venue reports a sale from history (Steam), which reaches back past any rule; a venue whose sold rows are only the ones
// still awaiting handover (market.com) leaves it null and the sale counts as now.
public sealed record SaleListing(
    long ItemId, string MarketHashName, decimal Price, int Status, int Position, string? OperatorRef = null, DateTimeOffset? SoldAt = null)
{
    // Past the buyer's handover: market.com keeps such a row (status 7) for days until the money settles.
    public bool HandedOver => Status > 2;
}

public sealed record SaleAdd(long AssetId, decimal Price, string? OperatorRef = null);