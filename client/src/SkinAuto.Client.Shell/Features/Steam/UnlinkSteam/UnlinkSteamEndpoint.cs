using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Steam.UnlinkSteam;

internal sealed class UnlinkSteamEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/steam/unlink", HandleAsync).WithTags("Steam");

    private static async Task<Ok<SteamStatusResponse>> HandleAsync(ISteamAuthenticator authenticator, CancellationToken cancellationToken)
    {
        await authenticator.UnlinkAsync(cancellationToken);
        return TypedResults.Ok(SteamStatusResponse.From(await authenticator.GetStatusAsync(cancellationToken)));
    }
}