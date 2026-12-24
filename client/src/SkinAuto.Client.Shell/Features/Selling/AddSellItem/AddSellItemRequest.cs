using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Selling.AddSellItem;

public sealed record AddSellItemRequest
{
    [OperatorName]
    public required string Operator { get; init; }

    // The venue's own routing tag, as the inventory listed it. Opaque here; only the owning venue reads it.
    public string? Ref { get; init; }

    public required string MarketHashName { get; init; }

    public string? Phase { get; init; }

    public string? Name { get; init; }

    public required decimal BasePrice { get; init; }

    public required decimal MinPrice { get; init; }

    public required bool Capped { get; init; }

    public required bool Undercut { get; init; }

    public required decimal PriceStep { get; init; }

    public required int Quantity { get; init; }
}