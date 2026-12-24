namespace SkinAuto.Client.Shell.Features.Buying.AddBuyItem;

public sealed record AddBuyItemRequest
{
    public required string Link { get; init; }

    public string? Name { get; init; }

    public required decimal BasePrice { get; init; }

    public required decimal MaxPrice { get; init; }

    public required bool Capped { get; init; }

    public required bool Undercut { get; init; }

    public required decimal PriceStep { get; init; }

    public required int Quantity { get; init; }

    public required bool SnipeEnabled { get; init; }

    public decimal? SnipePrice { get; init; }
}