using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Steam.SubmitSteamGuardCode;

internal sealed class SubmitSteamGuardCodeEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/steam/login/guard-code", HandleAsync).WithTags("Steam");

    private static async Task<Results<NoContent, BadRequest<string>>> HandleAsync(
        GuardCodeRequest request, ISteamAuthenticator authenticator, CancellationToken cancellationToken)
    {
        try
        {
            await authenticator.SubmitGuardCodeAsync((SteamGuardChannel)request.Channel, request.Code, cancellationToken);
            return TypedResults.NoContent();
        }
        catch (InvalidOperationException e)
        {
            return TypedResults.BadRequest(e.Message);
        }
    }
}