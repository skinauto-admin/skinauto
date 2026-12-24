using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Buying.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Buying.UpdateBuyItem;

internal sealed class UpdateBuyItemEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/api/buying/{id:guid}", HandleAsync).WithTags("Buying");

    private static async Task<Ok<BuyItemResponse>> HandleAsync(
        Guid id,
        UpdateBuyItemRequest request,
        UpdateBuyItemHandler handler,
        CancellationToken cancellationToken)
    {
        var view = await handler.HandleAsync(
            new UpdateBuyItemCommand(id, request.Name, request.BasePrice, request.MaxPrice, request.Capped, request.Undercut, request.PriceStep, request.Quantity, request.SnipeEnabled, request.SnipePrice, request.Enabled),
            cancellationToken);

        return TypedResults.Ok(BuyItemResponse.From(view));
    }
}