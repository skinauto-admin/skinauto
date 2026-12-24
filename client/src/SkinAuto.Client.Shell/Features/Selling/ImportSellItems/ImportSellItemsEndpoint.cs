using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Selling.Commands;
using SkinAuto.Client.Shell.Endpoints;
using SkinAuto.Client.Shell.Features.Lists;

namespace SkinAuto.Client.Shell.Features.Selling.ImportSellItems;

internal sealed class ImportSellItemsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/selling/import", HandleAsync).WithTags("Selling");

    // The body is the file as exported, read raw: the format is the handler's to judge, so a malformed file is refused
    // with its reason rather than as a model-binding 400.
    private static async Task<Ok<ImportListResponse>> HandleAsync(
        HttpRequest request,
        ImportSellItemsHandler handler,
        CancellationToken cancellationToken)
    {
        using var body = new MemoryStream();
        await request.Body.CopyToAsync(body, cancellationToken);
        return TypedResults.Ok(new ImportListResponse(await handler.HandleAsync(body.ToArray(), cancellationToken)));
    }
}