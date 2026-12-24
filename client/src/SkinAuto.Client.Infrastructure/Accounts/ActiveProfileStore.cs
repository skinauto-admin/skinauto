namespace SkinAuto.Client.Infrastructure.Accounts;

// Which profile the user is looking at. Not which one is trading - every profile trades at once - so this only seeds
// the scope for an API request that did not name a profile itself.
public sealed class ActiveProfileStore
{
    private readonly Lock _gate = new();
    private Guid? _profileId;

    public Guid? Current
    {
        get
        {
            lock (_gate)
            {
                return _profileId;
            }
        }
    }

    public void SetProfile(Guid? profileId)
    {
        lock (_gate)
        {
            _profileId = profileId;
        }
    }
}