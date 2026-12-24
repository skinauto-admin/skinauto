using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Buying.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Buying.ExportBuyItems;

internal sealed class ExportBuyItemsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/buying/export", HandleAsync).WithTags("Buying");

    private static async Task<FileContentHttpResult> HandleAsync(ExportBuyItemsHandler handler, CancellationToken cancellationToken) =>
        TypedResults.File(await handler.HandleAsync(cancellationToken), "application/json");
}