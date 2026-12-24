using SkinAuto.Client.Domain.Activity;

namespace SkinAuto.Client.Application.Updates;

public sealed class CheckForUpdateHandler(IUpdateInstaller installer, UpdateState state, IPurchaseLogStore purchases)
{
    public async Task HandleAsync(CancellationToken cancellationToken)
    {
        var staged = await installer.TryStageLatestAsync(cancellationToken);
        var previous = state.Set(staged);
        if (staged is not null && previous?.Version != staged.Version)
        {
            await purchases.AddAsync(PurchaseLog.CreateSystem(PurchaseStatus.UpdateAvailable, DateTimeOffset.UtcNow, staged.Version), cancellationToken);
        }
    }
}