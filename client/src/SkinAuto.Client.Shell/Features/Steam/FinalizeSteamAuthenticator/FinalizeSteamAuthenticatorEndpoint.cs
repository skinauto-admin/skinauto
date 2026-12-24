using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Steam.FinalizeSteamAuthenticator;

internal sealed class FinalizeSteamAuthenticatorEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/steam/authenticator/finalize", HandleAsync).WithTags("Steam");

    private static async Task<Ok<FinalizeResponse>> HandleAsync(
        FinalizeRequest request, ISteamAuthenticator authenticator, CancellationToken cancellationToken)
    {
        // Nothing to claim here any more: the lock is on the machine, which the first heartbeat after sign-in already
        // anchored. Linking a second Steam account is what profiles are for, so it must not move a licence.
        var linked = await authenticator.FinalizeAsync(request.ActivationCode, cancellationToken);
        return TypedResults.Ok(new FinalizeResponse(linked));
    }
}