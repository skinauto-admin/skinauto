using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Settings.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Settings.UpdateSettings;

internal sealed class UpdateSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/api/settings", HandleAsync).WithTags("Settings");

    private static async Task<Ok<SettingsResponse>> HandleAsync(
        UpdateSettingsRequest request,
        UpdateSettingsHandler handler,
        CancellationToken cancellationToken)
    {
        var view = await handler.HandleAsync(
            new UpdateSettingsCommand(
                request.Language,
                request.VerboseActivity,
                request.ActivityCollapsed,
                request.NotificationsEnabled,
                request.KeepRunningOnClose),
            cancellationToken);

        return TypedResults.Ok(SettingsResponse.From(view));
    }
}