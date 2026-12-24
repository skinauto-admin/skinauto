namespace SkinAuto.Client.Shell.Features.Settings.UpdateSettings;

// Every field is required, none defaulted: the PUT replaces the whole object, so an omitted flag would be written as
// this DTO's default rather than left alone - turning "keep running on close" back on behind the user. A caller that
// cannot send the full object (a stale bundle served after an update) has to fail loudly instead.
public sealed record UpdateSettingsRequest
{
    public required string Language { get; init; }

    public required bool VerboseActivity { get; init; }

    public required bool NotificationsEnabled { get; init; }

    public required bool ActivityCollapsed { get; init; }

    public required bool KeepRunningOnClose { get; init; }
}