using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Application.Settings.Commands;

public sealed class DismissOnboardingHandler(ISettingsStore settings)
{
    public async Task HandleAsync(CancellationToken cancellationToken = default)
    {
        var current = await settings.GetAsync(cancellationToken);
        current.DismissOnboarding();
        await settings.SaveAsync(current, cancellationToken);
    }
}