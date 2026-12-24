using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Domain;

// What is true of the app rather than of a venue. Currency, the live-feed toggle and the polling cadence each described
// one venue, so they left for OperatorConfig.
public sealed class Settings
{
    public const int SingletonId = 1;

    public int Id { get; private set; } = SingletonId;

    public string Language { get; private set; } = "en";

    public bool VerboseActivity { get; private set; }

    public bool ActivityCollapsed { get; private set; } = true;

    public bool DryRun { get; private set; }

    public bool NotificationsEnabled { get; private set; } = true;

    // Closing the window leaves the engine running instead of quitting. Only honoured where a tray icon is actually
    // live - without one to get back through, a hidden window is an unreachable one - so the shell reads this together
    // with the tray's own availability, never on its own.
    public bool KeepRunningOnClose { get; private set; } = true;

    // Kept here, not in the webview's storage: a shipped build serves the UI on a new port every launch, and the webview
    // keys its storage by origin, so a flag kept there was gone by the next start.
    public bool OnboardingDismissed { get; private set; }

    public void Update(
        string language,
        bool verboseActivity,
        bool activityCollapsed,
        bool notificationsEnabled,
        bool keepRunningOnClose)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            throw new DomainException(new DomainError("Language must be provided.", nameof(language)));
        }

        Language = language;
        VerboseActivity = verboseActivity;
        ActivityCollapsed = activityCollapsed;
        NotificationsEnabled = notificationsEnabled;
        KeepRunningOnClose = keepRunningOnClose;
    }

    public void SetDryRun(bool dryRun) => DryRun = dryRun;

    public void DismissOnboarding() => OnboardingDismissed = true;
}