using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Sending.ResolveConfirmation;

// Manual review of a held (unmatched) confirmation. {action} = allow | deny.
internal sealed class ResolveConfirmationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/steam/confirmations/{id}/{action}", HandleAsync).WithTags("Sending");

    private static async Task<Results<Ok<ConfirmationResolveResponse>, BadRequest<string>>> HandleAsync(
        string id, string action, ConfirmationCoordinator coordinator, CancellationToken cancellationToken)
    {
        if (action is not ("allow" or "deny"))
        {
            return TypedResults.BadRequest("action must be 'allow' or 'deny'.");
        }

        var accepted = await coordinator.ResolveHeldAsync(id, allow: action == "allow", cancellationToken);
        return accepted is null
            ? TypedResults.BadRequest("That confirmation is no longer pending on Steam. It may have expired or been answered on your phone.")
            : TypedResults.Ok(new ConfirmationResolveResponse(accepted.Value));
    }
}