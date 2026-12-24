using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Application.Settings.Commands;

public sealed record UpdateSettingsCommand(
    string Language,
    bool VerboseActivity,
    bool ActivityCollapsed,
    bool NotificationsEnabled,
    bool KeepRunningOnClose);

public sealed class UpdateSettingsHandler(ISettingsStore settings, ISecretStore secrets, ITrayIcon tray)
{
    public async Task<SettingsView> HandleAsync(UpdateSettingsCommand command, CancellationToken cancellationToken = default)
    {
        var current = await settings.GetAsync(cancellationToken);
        current.Update(
            command.Language,
            command.VerboseActivity,
            command.ActivityCollapsed,
            command.NotificationsEnabled,
            command.KeepRunningOnClose);
        await settings.SaveAsync(current, cancellationToken);

        return SettingsView.From(
            current, tray.IsSupported, await secrets.ContainsAsync(SecretNames.SteamMobileRefreshToken, cancellationToken));
    }
}