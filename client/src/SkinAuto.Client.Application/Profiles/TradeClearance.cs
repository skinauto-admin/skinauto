using SkinAuto.Client.Domain.Accounts;

namespace SkinAuto.Client.Application.Profiles;

// The persisted half of "may this profile have something resting on a venue". Startup reads it to decide whether a
// sweep is needed at all - sweeping every configured item on every venue is what made startup slow.
public sealed class TradeClearance(IProfileStore profiles, ProfileScope scope)
{
    // A profile that is gone has nothing left to sweep for.
    public async Task<bool> IsClearedAsync(CancellationToken cancellationToken = default) =>
        (await profiles.FindAsync(scope.Require(), cancellationToken))?.TradesCleared ?? true;

    public Task StartTradingAsync(CancellationToken cancellationToken = default) =>
        ApplyAsync(p => p.StartTrading(), cancellationToken);

    public Task ClearAsync(CancellationToken cancellationToken = default) =>
        ApplyAsync(p => p.ClearTrades(), cancellationToken);

    private async Task ApplyAsync(Action<Profile> change, CancellationToken cancellationToken)
    {
        if (await profiles.FindAsync(scope.Require(), cancellationToken) is { } profile)
        {
            change(profile);
            await profiles.UpdateAsync(profile, cancellationToken);
        }
    }
}