using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Selling.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Selling.ClearSellItems;

internal sealed class ClearSellItemsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/api/selling", HandleAsync).WithTags("Selling");

    private static async Task<NoContent> HandleAsync(ClearSellItemsHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(cancellationToken);
        return TypedResults.NoContent();
    }
}