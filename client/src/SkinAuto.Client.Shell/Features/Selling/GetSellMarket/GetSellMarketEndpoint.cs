using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Selling.Queries;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Selling.GetSellMarket;

public sealed record SellQuoteResponse(
    decimal? LowestAsk, decimal? MyAsk, int? Position, int? PositionEnd, int Owned, int Locked, long? ItemId, string? MarketUrl, decimal? BestBid);

internal sealed class GetSellMarketEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/selling/market", HandleAsync).WithTags("Selling");

    private static async Task<Ok<IReadOnlyDictionary<Guid, SellQuoteResponse>>> HandleAsync(
        GetSellMarketHandler handler,
        CancellationToken cancellationToken)
    {
        var quotes = await handler.HandleAsync(cancellationToken);
        var response = quotes.ToDictionary(kv => kv.Key, kv => new SellQuoteResponse(kv.Value.LowestAsk, kv.Value.MyAsk, kv.Value.Position, kv.Value.PositionEnd, kv.Value.Owned, kv.Value.Locked, kv.Value.ItemId, kv.Value.MarketUrl, kv.Value.BestBid));
        return TypedResults.Ok<IReadOnlyDictionary<Guid, SellQuoteResponse>>(response);
    }
}