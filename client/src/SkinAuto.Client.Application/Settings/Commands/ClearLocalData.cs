using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Application.Profiles.Commands;
using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Application.Settings.Commands;

public sealed class ClearLocalDataHandler(
    ILocalDataReset reset,
    TradingActivity trading,
    IProfileStore profiles,
    ProfileMarketTeardown teardown,
    EnsureViewedProfileHandler ensureProfile)
{
    public async Task HandleAsync(CancellationToken cancellationToken = default)
    {
        if (trading.AnyTrading)
        {
            throw new DomainException(new DomainError("Stop every profile's bot before clearing local data."));
        }

        foreach (var profile in await profiles.ListAsync(cancellationToken))
        {
            await teardown.TakeDownAsync(profile.Id, cancellationToken);
        }

        await reset.ClearAsync(cancellationToken);
        await ensureProfile.HandleAsync(cancellationToken);
    }
}