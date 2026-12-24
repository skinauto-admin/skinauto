using DomainSettings = SkinAuto.Client.Domain.Settings;

namespace SkinAuto.Client.Application.Settings;

public sealed record SettingsView(
    string Language,
    bool VerboseActivity,
    bool ActivityCollapsed,
    bool NotificationsEnabled,
    bool KeepRunningOnClose,
    bool TraySupported,
    bool SteamConnected,
    bool OnboardingDismissed)
{
    public static SettingsView From(DomainSettings settings, bool traySupported, bool steamConnected) =>
        new(
            settings.Language,
            settings.VerboseActivity,
            settings.ActivityCollapsed,
            settings.NotificationsEnabled,
            settings.KeepRunningOnClose,
            traySupported,
            steamConnected,
            settings.OnboardingDismissed);
}