using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Steam.AddSteamAuthenticator;

internal sealed class AddSteamAuthenticatorEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/steam/authenticator/add", HandleAsync).WithTags("Steam");

    private static async Task<Results<Ok<ActivationRequirementResponse>, BadRequest<string>>> HandleAsync(ISteamAuthenticator authenticator, CancellationToken cancellationToken)
    {
        try
        {
            var requirement = await authenticator.AddAuthenticatorAsync(cancellationToken);
            return TypedResults.Ok(new ActivationRequirementResponse(requirement.Channel.ToString().ToLowerInvariant(), requirement.PhoneHint));
        }
        catch (InvalidOperationException e)
        {
            return TypedResults.BadRequest(e.Message);
        }
    }
}