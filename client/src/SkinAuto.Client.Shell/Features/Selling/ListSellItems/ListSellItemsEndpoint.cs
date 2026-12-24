using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Selling.Queries;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Selling.ListSellItems;

internal sealed class ListSellItemsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/selling", HandleAsync).WithTags("Selling");

    private static async Task<Ok<IReadOnlyList<SellItemResponse>>> HandleAsync(ListSellItemsHandler handler, CancellationToken cancellationToken)
    {
        var items = await handler.HandleAsync(cancellationToken);
        return TypedResults.Ok<IReadOnlyList<SellItemResponse>>([.. items.Select(SellItemResponse.From)]);
    }
}