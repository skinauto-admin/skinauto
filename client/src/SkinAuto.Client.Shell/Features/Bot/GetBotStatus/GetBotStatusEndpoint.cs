using Microsoft.AspNetCore.Http.HttpResults;
using SkinAuto.Client.Application.Bot.Queries;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Bot.GetBotStatus;

internal sealed class GetBotStatusEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/bot/status", HandleAsync).WithTags("Bot");

    private static async Task<Ok<BotStatusResponse>> HandleAsync(GetBotStatusHandler handler, CancellationToken cancellationToken) =>
        TypedResults.Ok(BotStatusResponse.From(await handler.HandleAsync(cancellationToken)));
}