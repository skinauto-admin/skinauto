using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Sending.GetPendingConfirmations;

internal sealed class GetPendingConfirmationsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/steam/confirmations/pending", HandleAsync).WithTags("Sending");

    private static async Task<Ok<IReadOnlyList<PendingConfirmationResponse>>> HandleAsync(
        ISteamConfirmations confirmations, CancellationToken cancellationToken)
    {
        if (!await confirmations.IsReadyAsync(cancellationToken))
        {
            return TypedResults.Ok<IReadOnlyList<PendingConfirmationResponse>>([]);
        }

        var pending = await confirmations.FetchPendingAsync(cancellationToken) ?? [];
        return TypedResults.Ok<IReadOnlyList<PendingConfirmationResponse>>([.. pending.Select(PendingConfirmationResponse.From)]);
    }
}