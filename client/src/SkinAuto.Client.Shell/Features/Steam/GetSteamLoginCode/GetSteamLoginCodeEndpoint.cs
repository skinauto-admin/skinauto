using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Steam.GetSteamLoginCode;

internal sealed class GetSteamLoginCodeEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/steam/login-code", HandleAsync).WithTags("Steam");

    private static async Task<Results<Ok<LoginCodeResponse>, BadRequest<string>>> HandleAsync(ISteamAuthenticator authenticator, CancellationToken cancellationToken)
    {
        try
        {
            var result = await authenticator.GenerateLoginCodeAsync(cancellationToken);
            return TypedResults.Ok(new LoginCodeResponse(result.Code, result.SecondsRemaining));
        }
        catch (InvalidOperationException e)
        {
            return TypedResults.BadRequest(e.Message);
        }
    }
}