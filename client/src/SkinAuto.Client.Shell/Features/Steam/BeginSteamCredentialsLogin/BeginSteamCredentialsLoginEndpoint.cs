using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Steam.BeginSteamCredentialsLogin;

internal sealed class BeginSteamCredentialsLoginEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/steam/login/credentials", HandleAsync).WithTags("Steam");

    private static async Task<Results<Ok<CredentialChallengeResponse>, BadRequest<string>>> HandleAsync(
        CredentialsLoginRequest request, ISteamAuthenticator authenticator, CancellationToken cancellationToken)
    {
        try
        {
            var challenge = await authenticator.BeginCredentialsLoginAsync(request.Account, request.Password, cancellationToken);
            return TypedResults.Ok(new CredentialChallengeResponse([.. challenge.Guards.Select(g => (int)g)]));
        }
        catch (InvalidOperationException e)
        {
            return TypedResults.BadRequest(e.Message);
        }
    }
}