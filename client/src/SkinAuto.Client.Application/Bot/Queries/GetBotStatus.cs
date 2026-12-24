using SkinAuto.Client.Application.Bot.State;
namespace SkinAuto.Client.Application.Bot.Queries;

public sealed class GetBotStatusHandler(BotStatusReader status)
{
    public Task<BotStatusView> HandleAsync(CancellationToken cancellationToken = default) => status.ReadAsync(cancellationToken);
}