using SkinAuto.Client.Application.Bot.Queries;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Bot.GetPurchases;

public sealed record PurchaseLogResponse
{
    public required Guid Id { get; init; }

    // Null for the log's own rows: a bot start belongs to no venue.
    [OperatorName]
    public string? Operator { get; init; }

    public string? Group { get; init; }

    public string? ImageUrl { get; init; }

    public required string MarketHashName { get; init; }

    public required decimal Price { get; init; }

    // The currency the price was in when the row was written, so switching account currency cannot relabel history.
    // Null on system rows and on rows written before it was recorded; the UI then shows a bare number.
    public string? Currency { get; init; }

    public int? Count { get; init; }

    public required string Status { get; init; }

    public string? Stage { get; init; }

    public required DateTimeOffset Timestamp { get; init; }

    public static PurchaseLogResponse From(PurchaseLogView view) => new()
    {
        Id = view.Id,
        Operator = OperatorIds.NameOrNull(view.Operator),
        Group = view.Presentation?.Group,
        ImageUrl = view.Presentation?.ImageUrl,
        MarketHashName = view.MarketHashName,
        Price = view.Price,
        Currency = view.Currency,
        Count = view.Count,
        Status = view.Status,
        Stage = view.Stage,
        Timestamp = view.Timestamp,
    };
}