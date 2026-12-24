namespace SkinAuto.Client.Domain.Trading;

public enum AskAction
{
    None,
    Place,
}

public readonly record struct AskInstruction(AskAction Action, decimal Price)
{
    public static readonly AskInstruction None = new(AskAction.None, 0m);

    public static AskInstruction Place(decimal price) => new(AskAction.Place, price);
}