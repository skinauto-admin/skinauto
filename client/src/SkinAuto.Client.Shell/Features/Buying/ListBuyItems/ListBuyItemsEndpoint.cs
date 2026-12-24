using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Buying.Queries;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Buying.ListBuyItems;

internal sealed class ListBuyItemsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/buying", HandleAsync).WithTags("Buying");

    private static async Task<Ok<IReadOnlyList<BuyItemResponse>>> HandleAsync(ListBuyItemsHandler handler, CancellationToken cancellationToken)
    {
        var items = await handler.HandleAsync(cancellationToken);
        return TypedResults.Ok<IReadOnlyList<BuyItemResponse>>([.. items.Select(BuyItemResponse.From)]);
    }
}