using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Steam.PollSteamLogin;

internal sealed class PollSteamLoginEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/steam/login/poll", HandleAsync).WithTags("Steam");

    private static async Task<Ok<LoginPollResponse>> HandleAsync(ISteamAuthenticator authenticator, CancellationToken cancellationToken)
    {
        var poll = await authenticator.PollLoginAsync(cancellationToken);
        return TypedResults.Ok(new LoginPollResponse(poll.Completed, poll.NewChallengeUrl, poll.Expired, poll.Refused));
    }
}