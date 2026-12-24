using SkinAuto.Client.Application.Bot.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Bot.StopBot;

internal sealed class StopBotEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/bot/buying/stop", async (StopBuyingHandler handler, CancellationToken cancellationToken) =>
            TypedResults.Ok(BotStatusResponse.From(await handler.HandleAsync(cancellationToken)))).WithTags("Bot");
        app.MapPost("/api/bot/selling/stop", async (StopSellingHandler handler, CancellationToken cancellationToken) =>
            TypedResults.Ok(BotStatusResponse.From(await handler.HandleAsync(cancellationToken)))).WithTags("Bot");
    }
}