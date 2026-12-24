using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Bot.Commands;
using SkinAuto.Client.Application.Bot.Queries;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Bot.SetDryRun;

// Dev-only in effect: in shipped builds the policy can't toggle, so this returns the unchanged (live) status.
internal sealed class SetDryRunEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/bot/dry-run", HandleAsync).WithTags("Bot");

    private static async Task<Ok<BotStatusResponse>> HandleAsync(
        SetDryRunRequest request,
        SetDryRunHandler setDryRun,
        GetBotStatusHandler status,
        CancellationToken cancellationToken)
    {
        await setDryRun.HandleAsync(new SetDryRunCommand(request.Enabled), cancellationToken);
        return TypedResults.Ok(BotStatusResponse.From(await status.HandleAsync(cancellationToken)));
    }
}