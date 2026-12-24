using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Update.ApplyUpdate;

internal sealed class ApplyUpdateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/update/apply", HandleAsync).WithTags("Update");

    // Applies the pending update and relaunches. On success the process exits mid-request, so the response
    // only ever returns when there was nothing to apply (dev/unpackaged) — the frontend treats it as fire-and-forget.
    private static async Task<Ok<bool>> HandleAsync(IUpdateInstaller installer, CancellationToken cancellationToken)
    {
        var applied = await installer.TryApplyAndRestartAsync(cancellationToken);
        return TypedResults.Ok(applied);
    }
}