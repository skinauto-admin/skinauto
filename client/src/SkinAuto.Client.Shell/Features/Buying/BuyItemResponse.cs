using SkinAuto.Client.Application.Buying;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Buying;

public sealed record BuyItemResponse
{
    public required Guid Id { get; init; }

    [OperatorName]
    public required string Operator { get; init; }

    // The venue's own routing tag, opaque here and handed back when this item is queried again.
    public string? Ref { get; init; }

    public string? Group { get; init; }

    public string? ImageUrl { get; init; }

    public string? MarketUrl { get; init; }

    public required string Name { get; init; }

    public required string MarketHashName { get; init; }

    public string? Phase { get; init; }

    public string? MarketLink { get; init; }

    public required string Currency { get; init; }

    public required bool CurrencyMismatch { get; init; }

    public required decimal BasePrice { get; init; }

    public required decimal MaxPrice { get; init; }

    public required bool Capped { get; init; }

    public required bool Undercut { get; init; }

    public required decimal PriceStep { get; init; }

    public required int Quantity { get; init; }

    public required bool SnipeEnabled { get; init; }

    public required decimal SnipePrice { get; init; }

    public required bool Enabled { get; init; }

    public required bool Active { get; init; }

    public required bool Suppressed { get; init; }

    public static BuyItemResponse From(BuyItemView view) => new()
    {
        Id = view.Id,
        Operator = OperatorIds.Name(view.Operator),
        Ref = view.OperatorRef,
        Group = view.Presentation?.Group,
        ImageUrl = view.Presentation?.ImageUrl,
        MarketUrl = view.Presentation?.MarketUrl,
        Name = view.Name,
        MarketHashName = view.MarketHashName,
        Phase = view.Phase,
        MarketLink = view.MarketLink,
        Currency = view.Currency,
        CurrencyMismatch = view.CurrencyMismatch,
        BasePrice = view.BasePrice,
        MaxPrice = view.MaxPrice,
        Capped = view.Capped,
        Undercut = view.Undercut,
        PriceStep = view.PriceStep,
        Quantity = view.Quantity,
        SnipeEnabled = view.SnipeEnabled,
        SnipePrice = view.SnipePrice,
        Enabled = view.Enabled,
        Active = view.Active,
        Suppressed = view.Suppressed,
    };
}