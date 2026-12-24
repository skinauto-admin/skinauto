namespace SkinAuto.Client.Domain.Trading;

public enum BidAction
{
    None,
    Place,
}

public readonly record struct BidInstruction(BidAction Action, decimal Price)
{
    public static readonly BidInstruction None = new(BidAction.None, 0m);

    public static BidInstruction Place(decimal price) => new(BidAction.Place, price);
}