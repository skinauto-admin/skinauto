using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Selling.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Selling.ExportSellItems;

internal sealed class ExportSellItemsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/selling/export", HandleAsync).WithTags("Selling");

    private static async Task<FileContentHttpResult> HandleAsync(ExportSellItemsHandler handler, CancellationToken cancellationToken) =>
        TypedResults.File(await handler.HandleAsync(cancellationToken), "application/json");
}