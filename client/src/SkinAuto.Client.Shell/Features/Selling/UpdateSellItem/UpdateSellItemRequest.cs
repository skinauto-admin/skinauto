namespace SkinAuto.Client.Shell.Features.Selling.UpdateSellItem;

public sealed record UpdateSellItemRequest
{
    public required string Name { get; init; }

    public required decimal BasePrice { get; init; }

    public required decimal MinPrice { get; init; }

    public required bool Capped { get; init; }

    public required bool Undercut { get; init; }

    public required decimal PriceStep { get; init; }

    public required int Quantity { get; init; }

    public required bool Enabled { get; init; }
}