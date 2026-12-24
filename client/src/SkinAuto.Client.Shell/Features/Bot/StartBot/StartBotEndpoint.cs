using SkinAuto.Client.Application.Bot.Commands;
using SkinAuto.Client.Shell.Endpoints;

namespace SkinAuto.Client.Shell.Features.Bot.StartBot;

internal sealed class StartBotEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/bot/buying/start", async (StartBuyingHandler handler, CancellationToken cancellationToken) =>
            TypedResults.Ok(BotStatusResponse.From(await handler.HandleAsync(cancellationToken)))).WithTags("Bot");
        app.MapPost("/api/bot/selling/start", async (StartSellingHandler handler, CancellationToken cancellationToken) =>
            TypedResults.Ok(BotStatusResponse.From(await handler.HandleAsync(cancellationToken)))).WithTags("Bot");
    }
}