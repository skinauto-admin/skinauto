namespace SkinAuto.Client.Application.Profiles;

// Whether this profile's in-memory ledgers account for everything it may have resting on a venue - true only once
// startup confirmed nothing was left over from before. Per profile and in memory on purpose: an account switch drops the
// ledgers along with this, so a fresh instance starts out unconfirmed and that session's stop cannot vouch for a clean
// venue it never saw.
public sealed class RestingTradeCoverage
{
    private volatile bool _confirmed;

    public bool Confirmed => _confirmed;

    public void Confirm() => _confirmed = true;
}