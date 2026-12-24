using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Selling.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Selling.UpdateSellItem;

internal sealed class UpdateSellItemEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/api/selling/{id:guid}", HandleAsync).WithTags("Selling");

    private static async Task<Ok<SellItemResponse>> HandleAsync(
        Guid id,
        UpdateSellItemRequest request,
        UpdateSellItemHandler handler,
        CancellationToken cancellationToken)
    {
        var view = await handler.HandleAsync(
            new UpdateSellItemCommand(id, request.Name, request.BasePrice, request.MinPrice, request.Capped, request.Undercut, request.PriceStep, request.Quantity, request.Enabled),
            cancellationToken);

        return TypedResults.Ok(SellItemResponse.From(view));
    }
}