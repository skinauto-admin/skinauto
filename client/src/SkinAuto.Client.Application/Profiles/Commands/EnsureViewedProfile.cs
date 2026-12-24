namespace SkinAuto.Client.Application.Profiles.Commands;

// Every owned row hangs off a profile, so the app must never be without one: first run, and right after a local-data
// wipe, get a Default; otherwise the one last looked at, so a restart puts the user back where they left off.
public sealed class EnsureViewedProfileHandler(IProfileStore profiles, IViewedProfile viewed)
{
    public const string DefaultProfileName = "Default";

    public async Task HandleAsync(CancellationToken cancellationToken = default)
    {
        var existing = (await profiles.ListAsync(cancellationToken)).MaxBy(p => p.LastViewedAt);
        var profile = existing ?? await profiles.CreateAsync(DefaultProfileName, cancellationToken);
        viewed.Switch(profile.Id);
    }
}