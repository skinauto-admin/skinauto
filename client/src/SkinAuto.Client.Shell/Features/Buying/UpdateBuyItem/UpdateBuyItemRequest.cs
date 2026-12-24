namespace SkinAuto.Client.Shell.Features.Buying.UpdateBuyItem;

public sealed record UpdateBuyItemRequest
{
    public required string Name { get; init; }

    public required decimal BasePrice { get; init; }

    public required decimal MaxPrice { get; init; }

    public required bool Capped { get; init; }

    public required bool Undercut { get; init; }

    public required decimal PriceStep { get; init; }

    public required int Quantity { get; init; }

    public required bool SnipeEnabled { get; init; }

    public decimal? SnipePrice { get; init; }

    public required bool Enabled { get; init; }
}