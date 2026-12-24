using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Buying.Queries;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Buying.GetItemInfo;

internal sealed class GetItemInfoEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/buying/item-info", HandleAsync).WithTags("Buying");

    private static async Task<Results<Ok<ItemInfoResponse>, NoContent>> HandleAsync(
        string @operator,
        string hashName,
        string? @ref,
        GetItemInfoHandler handler,
        CancellationToken cancellationToken)
    {
        var venue = OperatorIds.Parse(@operator);
        var view = await handler.HandleAsync(venue, new ItemRef(hashName, null, @ref), cancellationToken);
        return view is null ? TypedResults.NoContent() : TypedResults.Ok(ItemInfoResponse.From(view));
    }
}