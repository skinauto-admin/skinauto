using SkinAuto.Client.Application.Profiles;

namespace SkinAuto.Client.Application.Bot.Commands;

public sealed record SetDryRunCommand(bool Enabled);

public sealed class SetDryRunHandler(
    IBuyExecutionPolicy policy, IConfirmationSendPolicy confirmPolicy, ISettingsStore settings, IUiNotifier notifier, ProfileScope profile)
{
    public async Task HandleAsync(SetDryRunCommand command, CancellationToken cancellationToken = default)
    {
        if (!policy.CanToggle)
        {
            return;
        }

        policy.SetDryRun(command.Enabled);
        confirmPolicy.SetDryRun(command.Enabled);
        var current = await settings.GetAsync(cancellationToken);
        current.SetDryRun(command.Enabled);
        await settings.SaveAsync(current, cancellationToken);
        // Dry run is one switch for the whole app, but it shows on a status card, and the card on screen belongs to this
        // profile.
        notifier.BotStatusChanged(profile.Require());
    }
}