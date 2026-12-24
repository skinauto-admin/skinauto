using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Settings.Queries;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Settings.GetSettings;

internal sealed class GetSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/settings", HandleAsync).WithTags("Settings");

    private static async Task<Ok<SettingsResponse>> HandleAsync(
        GetSettingsHandler handler,
        CancellationToken cancellationToken)
    {
        var view = await handler.HandleAsync(cancellationToken);
        return TypedResults.Ok(SettingsResponse.From(view));
    }
}