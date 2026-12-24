using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Sending.GetTradeLog;

internal sealed class GetTradeLogEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/trade-log", HandleAsync).WithTags("Sending");

    private static async Task<Ok<IReadOnlyList<TradeLogResponse>>> HandleAsync(ITradeLogStore store, CancellationToken cancellationToken)
    {
        var entries = await store.ListAsync(cancellationToken);
        return TypedResults.Ok<IReadOnlyList<TradeLogResponse>>([.. entries.Select(TradeLogResponse.From)]);
    }
}