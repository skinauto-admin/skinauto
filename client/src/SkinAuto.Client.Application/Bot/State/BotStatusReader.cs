namespace SkinAuto.Client.Application.Bot.State;

public sealed class BotStatusReader(IBotState state, IPurchaseLogStore purchases, IBuyExecutionPolicy policy)
{
    public async Task<BotStatusView> ReadAsync(CancellationToken cancellationToken = default)
    {
        var midnight = new DateTimeOffset(DateTimeOffset.UtcNow.Date, TimeSpan.Zero);
        var today = await purchases.TotalsSinceAsync(midnight, cancellationToken);
        var current = state.Current;
        return new BotStatusView(
            current.Buying,
            current.Selling,
            current.LastEventAt,
            today,
            policy.CanToggle,
            policy.DryRun);
    }
}