using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Domain.Activity;

namespace SkinAuto.Client.Application.Bot.Commands;

public sealed class StopBuyingHandler(BotStatusReader status, IBotState state, IPurchaseLogStore purchases)
{
    public async Task<BotStatusView> HandleAsync(CancellationToken cancellationToken = default)
    {
        state.StopBuying();
        await purchases.AddAsync(PurchaseLog.CreateSystem(PurchaseStatus.BuyingStopped, DateTimeOffset.UtcNow), cancellationToken);
        return await status.ReadAsync(cancellationToken);
    }
}