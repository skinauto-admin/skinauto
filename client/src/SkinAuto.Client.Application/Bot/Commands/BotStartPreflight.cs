using SkinAuto.Client.Application.Startup;
using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Application.Bot.Commands;

public sealed class BotStartPreflight(
    IBuyExecutionPolicy policy, ISteamTokenProvider steam, StartupChecks startup)
{
    public async Task EnsureReadyAsync(CancellationToken cancellationToken = default)
    {
        // Startup takes down what a hard-killed session left resting; starting on top of that sweep would race it.
        await startup.WaitAsync(cancellationToken);

        // A dry run places no order and moves no item, so it needs no custody.
        if (policy.DryRun)
        {
            return;
        }

        if (!await steam.IsConnectedAsync(cancellationToken))
        {
            throw new DomainException(new DomainError(
                "Connect your Steam account in Settings before starting.", "steam"));
        }
    }
}