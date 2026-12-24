using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Steam.AcknowledgeSteamBackups;

internal sealed class AcknowledgeSteamBackupsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/steam/backups/ack", HandleAsync).WithTags("Steam");

    private static async Task<Ok<SteamStatusResponse>> HandleAsync(ISteamAuthenticator authenticator, CancellationToken cancellationToken)
    {
        await authenticator.AcknowledgeBackupsAsync(cancellationToken);
        return TypedResults.Ok(SteamStatusResponse.From(await authenticator.GetStatusAsync(cancellationToken)));
    }
}