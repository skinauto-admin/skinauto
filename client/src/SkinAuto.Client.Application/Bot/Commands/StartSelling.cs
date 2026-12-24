using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Domain.Activity;

namespace SkinAuto.Client.Application.Bot.Commands;

public sealed class StartSellingHandler(BotStatusReader status, IBotState state, IPurchaseLogStore purchases, BotStartPreflight preflight, TradeClearance clearance)
{
    public async Task<BotStatusView> HandleAsync(CancellationToken cancellationToken = default)
    {
        await preflight.EnsureReadyAsync(cancellationToken);
        await clearance.StartTradingAsync(cancellationToken);
        state.StartSelling();
        await purchases.AddAsync(PurchaseLog.CreateSystem(PurchaseStatus.SellingStarted, DateTimeOffset.UtcNow), cancellationToken);
        return await status.ReadAsync(cancellationToken);
    }
}