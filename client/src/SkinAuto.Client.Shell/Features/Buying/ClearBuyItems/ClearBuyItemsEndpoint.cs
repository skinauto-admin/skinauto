using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Buying.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Buying.ClearBuyItems;

internal sealed class ClearBuyItemsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/api/buying", HandleAsync).WithTags("Buying");

    private static async Task<NoContent> HandleAsync(ClearBuyItemsHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(cancellationToken);
        return TypedResults.NoContent();
    }
}