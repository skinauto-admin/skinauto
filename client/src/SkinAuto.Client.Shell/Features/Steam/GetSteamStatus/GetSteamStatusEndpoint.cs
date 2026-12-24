using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Steam.GetSteamStatus;

internal sealed class GetSteamStatusEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/steam/status", HandleAsync).WithTags("Steam");

    private static async Task<Ok<SteamStatusResponse>> HandleAsync(ISteamAuthenticator authenticator, CancellationToken cancellationToken) =>
        TypedResults.Ok(SteamStatusResponse.From(await authenticator.GetStatusAsync(cancellationToken)));
}