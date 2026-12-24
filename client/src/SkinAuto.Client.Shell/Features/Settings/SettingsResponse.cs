using SkinAuto.Client.Application.Settings;

namespace SkinAuto.Client.Shell.Features.Settings;

public sealed record SettingsResponse
{
    public required string Language { get; init; }

    public required bool VerboseActivity { get; init; }

    public required bool NotificationsEnabled { get; init; }

    public required bool ActivityCollapsed { get; init; }

    public required bool KeepRunningOnClose { get; init; }

    // Whether this build can put an icon in the tray at all. The frontend hides the close-behaviour toggle off this
    // rather than sniffing the platform, so adding a second tray backend later is a DI change and nothing else.
    public required bool TraySupported { get; init; }

    // Steam is the one connection bot-start depends on, so the sidebar badge still reads it from here.
    public required bool SteamConnected { get; init; }

    public required bool OnboardingDismissed { get; init; }

    public static SettingsResponse From(SettingsView view) => new()
    {
        Language = view.Language,
        VerboseActivity = view.VerboseActivity,
        NotificationsEnabled = view.NotificationsEnabled,
        ActivityCollapsed = view.ActivityCollapsed,
        KeepRunningOnClose = view.KeepRunningOnClose,
        TraySupported = view.TraySupported,
        SteamConnected = view.SteamConnected,
        OnboardingDismissed = view.OnboardingDismissed,
    };
}