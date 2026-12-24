using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Buying.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Buying.RemoveBuyItem;

internal sealed class RemoveBuyItemEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/api/buying/{id:guid}", HandleAsync).WithTags("Buying");

    private static async Task<NoContent> HandleAsync(Guid id, RemoveBuyItemHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(id, cancellationToken);
        return TypedResults.NoContent();
    }
}