using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Steam.RevealSteamRevocationCode;

internal sealed class RevealSteamRevocationCodeEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/steam/revocation-code", HandleAsync).WithTags("Steam");

    private static async Task<Results<Ok<RevocationCodeResponse>, BadRequest<string>>> HandleAsync(
        ISteamAuthenticator authenticator, CancellationToken cancellationToken)
    {
        try
        {
            return TypedResults.Ok(new RevocationCodeResponse(await authenticator.RevealRevocationCodeAsync(cancellationToken)));
        }
        catch (InvalidOperationException e)
        {
            return TypedResults.BadRequest(e.Message);
        }
    }
}