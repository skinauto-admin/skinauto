namespace SkinAuto.Client.Application.Profiles;

// Which profile to name on something the user sees outside the app's own screens. Null while there is only one profile:
// every profile trades at once, so an unattributed "bought X" leaves the user guessing which account to look at - but
// naming the only profile there is would be noise on every notification the app sends.
public sealed class ProfileLabel(IProfileStore profiles, ProfileScope scope)
{
    public async Task<string?> CurrentAsync(CancellationToken cancellationToken = default)
    {
        var all = await profiles.ListAsync(cancellationToken);
        return all.Count > 1 ? all.FirstOrDefault(p => p.Id == scope.Require())?.Name : null;
    }
}