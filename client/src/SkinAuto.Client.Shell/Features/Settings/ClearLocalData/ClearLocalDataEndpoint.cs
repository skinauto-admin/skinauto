using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Settings.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Settings.ClearLocalData;

internal sealed class ClearLocalDataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/local-data/clear", HandleAsync).WithTags("Settings");

    private static async Task<NoContent> HandleAsync(ClearLocalDataHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(cancellationToken);
        return TypedResults.NoContent();
    }
}