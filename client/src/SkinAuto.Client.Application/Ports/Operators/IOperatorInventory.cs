using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Ports.Operators;

public interface IOperatorInventory
{
    Task<IReadOnlyList<InventoryItem>> GetInventoryAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default);

    // Asks the venue to re-read what it holds for us, for venues that keep their own copy of the Steam inventory.
    // A venue reading custody live no-ops; kept separate from the read so a UI query stays cheap.
    Task RefreshInventoryAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default);

    // Like RefreshInventoryAsync but for everything the venue could hold, not only what is in play: the "pick from what
    // I own" dialog has no inPlay set to narrow by, and a venue that caches (market.com) shows a stale copy until it is
    // told to re-read. A venue reading custody live no-ops.
    Task RefreshAllInventoryAsync(CancellationToken cancellationToken = default);

    // Everything the venue holds for us, for the "pick from what I own" dialog. Deliberately a separate method
    // rather than an empty inPlay: a venue fronting several hosts must poll all of them here, and that cost should
    // be obvious at the call site instead of hiding behind an empty collection.
    Task<IReadOnlyList<InventoryItem>> GetAllInventoryAsync(CancellationToken cancellationToken = default);
}

// Marketable is false while a copy is owned but not yet sellable — a Steam market purchase is locked for 7 days and
// a TM trade hold behaves the same way. Venue-generic on purpose: the sell path filters on it with no venue branch.
public sealed record InventoryItem(long AssetId, string MarketHashName, bool Tradable, bool Marketable = true, string? OperatorRef = null)
{
    public bool Sellable => Tradable && Marketable;

    // Owned, and not sellable yet. The distinction the UI needs: a rule with only locked copies lists nothing and is
    // working correctly, which is indistinguishable from broken unless it is counted and said out loud.
    public bool Locked => !Sellable;
}