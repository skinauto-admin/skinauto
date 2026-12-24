using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Application.Settings.Queries;

public sealed class GetSettingsHandler(ISettingsStore settings, ISecretStore secrets, ITrayIcon tray)
{
    public async Task<SettingsView> HandleAsync(CancellationToken cancellationToken = default) =>
        SettingsView.From(
            await settings.GetAsync(cancellationToken),
            tray.IsSupported,
            await secrets.ContainsAsync(SecretNames.SteamMobileRefreshToken, cancellationToken));
}