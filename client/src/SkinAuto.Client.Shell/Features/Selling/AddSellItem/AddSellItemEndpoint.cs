using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Selling.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Selling.AddSellItem;

internal sealed class AddSellItemEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/selling", HandleAsync).WithTags("Selling");

    private static async Task<Ok<SellItemResponse>> HandleAsync(
        AddSellItemRequest request,
        AddSellItemHandler handler,
        CancellationToken cancellationToken)
    {
        var view = await handler.HandleAsync(
            new AddSellItemCommand(OperatorIds.Parse(request.Operator), request.Ref, request.MarketHashName, request.Phase, request.Name, request.BasePrice, request.MinPrice, request.Capped, request.Undercut, request.PriceStep, request.Quantity),
            cancellationToken);

        return TypedResults.Ok(SellItemResponse.From(view));
    }
}