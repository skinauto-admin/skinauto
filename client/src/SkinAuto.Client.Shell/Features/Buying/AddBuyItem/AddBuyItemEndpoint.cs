using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Buying.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Buying.AddBuyItem;

internal sealed class AddBuyItemEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/buying", HandleAsync).WithTags("Buying");

    private static async Task<Ok<BuyItemResponse>> HandleAsync(
        AddBuyItemRequest request,
        AddBuyItemHandler handler,
        CancellationToken cancellationToken)
    {
        var view = await handler.HandleAsync(
            new AddBuyItemCommand(request.Link, request.Name, request.BasePrice, request.MaxPrice, request.Capped, request.Undercut, request.PriceStep, request.Quantity, request.SnipeEnabled, request.SnipePrice),
            cancellationToken);

        return TypedResults.Ok(BuyItemResponse.From(view));
    }
}