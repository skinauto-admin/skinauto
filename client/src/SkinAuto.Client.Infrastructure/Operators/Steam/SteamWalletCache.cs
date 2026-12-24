using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// The wallet comes off an HTML page, and the Steam Market probes watched that page answer 429 while the order book kept returning 200 in
// the same minute. So it is read once and held briefly: the tick, the fee split and the minimums never move, and the
// balance beside them is stale by at most one cycle.
//
// It is also what SteamOperator.Rules reads. Rules is a synchronous property, so it can only ever report a wallet that
// has already been fetched - which is why readiness refuses to trade until one has been.
internal sealed class SteamWalletCache : IVenueAccountCache
{
    private SteamWallet? _wallet;
    private DateTimeOffset _readAt;

    public SteamWallet? Last => _wallet;

    public bool IsFresh(TimeSpan ttl) => _wallet is not null && DateTimeOffset.UtcNow - _readAt < ttl;

    public void Set(SteamWallet wallet)
    {
        _wallet = wallet;
        _readAt = DateTimeOffset.UtcNow;
    }

    public void Clear()
    {
        _wallet = null;
        _readAt = default;
    }
}