using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Buying.Queries;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Buying.GetBuyMarket;

public sealed record MarketQuoteResponse(decimal? Price, decimal? Bid, decimal? MyBid, int? Position);

internal sealed class GetBuyMarketEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/buying/market", HandleAsync).WithTags("Buying");

    private static async Task<Ok<IReadOnlyDictionary<Guid, MarketQuoteResponse>>> HandleAsync(
        GetBuyMarketHandler handler,
        CancellationToken cancellationToken)
    {
        var quotes = await handler.HandleAsync(cancellationToken);
        var response = quotes.ToDictionary(kv => kv.Key, kv => new MarketQuoteResponse(kv.Value.Price, kv.Value.Bid, kv.Value.MyBid, kv.Value.Position));
        return TypedResults.Ok<IReadOnlyDictionary<Guid, MarketQuoteResponse>>(response);
    }
}