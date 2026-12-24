using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Steam.BeginSteamQrLogin;

internal sealed class BeginSteamQrLoginEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/steam/login/qr", HandleAsync).WithTags("Steam");

    private static async Task<Ok<QrChallengeResponse>> HandleAsync(ISteamAuthenticator authenticator, CancellationToken cancellationToken) =>
        TypedResults.Ok(new QrChallengeResponse((await authenticator.BeginQrLoginAsync(cancellationToken)).ChallengeUrl));
}