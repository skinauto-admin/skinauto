namespace SkinAuto.Client.Domain.Operators;

// Venues address a resting order or a listing by hash, never by variant: two Doppler phases of one skin share one
// order, and the cancel call takes no phase. So the bot's own ledgers key on this, not on a full ItemRef.
public readonly record struct ItemKey(OperatorId Operator, string MarketHashName, string? OperatorRef)
{
    public static ItemKey For(OperatorId @operator, ItemRef item) => new(@operator, item.MarketHashName, item.OperatorRef);

    public ItemRef ToRef() => new(MarketHashName, null, OperatorRef);
}