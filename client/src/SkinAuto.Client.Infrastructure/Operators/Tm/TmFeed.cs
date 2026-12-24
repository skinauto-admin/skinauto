using Centrifugal.Centrifuge;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

internal sealed class TmFeed(IServiceScopeFactory scopeFactory, ILogger<TmFeed> logger) : IOperatorFeed
{
    private readonly SemaphoreSlim _dispatchGate = new(1, 1);
    private readonly Dictionary<Game, IReadOnlyDictionary<long, string>> _names = [];
    private CentrifugeClient? _client;
    private IReadOnlyCollection<Channel> _channels = [];
    private Guid _account;
    private volatile bool _connected;
    private volatile IReadOnlyDictionary<Channel, IReadOnlySet<string>> _watched = new Dictionary<Channel, IReadOnlySet<string>>();

    public OperatorId Operator => OperatorId.Tm;

    public bool IsConnected => _connected;

    public void SetWatched(FeedWatchlist watchlist)
    {
        _account = watchlist.Account;
        _watched = watchlist.Items
            .GroupBy(w => new Channel(GameOf(w.Item), w.Currency))
            .ToDictionary(g => g.Key, g => (IReadOnlySet<string>)g.Select(w => w.Item.MarketHashName).ToHashSet(StringComparer.Ordinal));
    }

    public async Task StartAsync(Func<FeedListing, CancellationToken, Task> onListing, CancellationToken cancellationToken = default)
    {
        var channels = _watched.Keys.ToList();
        if (channels.Count == 0)
        {
            await StopAsync(cancellationToken);
            return;
        }

        // A channel is named after a game and a currency, so a profile joining, leaving or pricing in another currency
        // means the subscriptions are wrong.
        if (_client != null && !channels.ToHashSet().SetEquals(_channels))
        {
            await StopAsync(cancellationToken);
        }

        if (_client != null)
        {
            return;
        }

        var names = await SnapshotNamesAsync([.. channels.Select(c => c.Game).Distinct()], cancellationToken);
        if (names == null)
        {
            // The dictionary that decodes name_id isn't seeded yet; stay down and let the next tick try again.
            return;
        }

        _names.Clear();
        foreach (var (game, map) in names)
        {
            _names[game] = map;
        }

        _channels = channels;
        _client = Connect(channels, onListing);
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        _connected = false;
        var client = _client;
        _client = null;
        _channels = [];
        _names.Clear();
        if (client != null)
        {
            client.Disconnect();
            await client.DisposeAsync();
            logger.Disconnected();
        }
    }

    private CentrifugeClient Connect(IReadOnlyCollection<Channel> channels, Func<FeedListing, CancellationToken, Task> onListing)
    {
        var options = new CentrifugeClientOptions { GetToken = FetchTokenAsync };
        var client = new CentrifugeClient(TmHosts.WebSocketUrl, options);
        client.Connected += (_, _) =>
        {
            _connected = true;
            logger.Connected();
        };
        client.Disconnected += (_, _) =>
        {
            _connected = false;
            logger.Disconnected();
        };

        foreach (var channel in channels)
        {
            var subscribed = channel;
            var subscription = client.NewSubscription(TmHosts.Channel(channel.Game, channel.Currency));
            subscription.Publication += async (_, e) =>
            {
                try
                {
                    await DispatchAsync(subscribed, e.Data, onListing);
                }
                catch
                {
                    // Malformed / unexpected frame - skip it, the feed keeps running.
                }
            };
            subscription.Subscribe();
        }

        client.Connect();
        return client;
    }

    private async Task<Dictionary<Game, IReadOnlyDictionary<long, string>>?> SnapshotNamesAsync(IReadOnlyCollection<Game> games, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var cache = scope.ServiceProvider.GetRequiredService<INameIdCacheStore>();
        var snapshots = new Dictionary<Game, IReadOnlyDictionary<long, string>>();
        foreach (var game in games)
        {
            var map = await cache.SnapshotAsync(game, cancellationToken);
            if (map.Count == 0)
            {
                return null;
            }

            snapshots[game] = map;
        }

        return snapshots;
    }

    // The channels are public, so any profile trading here can open the connection - but it is opened with one named
    // profile's key rather than whichever one the user happens to be looking at. Any subscribed game's domain issues a
    // valid token, since the market's wallet and token are account-wide.
    private async Task<string> FetchTokenAsync()
    {
        using var scope = new ProfileScopeFactory(scopeFactory, _account).CreateScope();
        var market = scope.ServiceProvider.GetRequiredService<ITmClient>();
        return await market.GetWsTokenAsync(_channels.First().Game);
    }

    private async Task DispatchAsync(Channel channel, ReadOnlyMemory<byte> data, Func<FeedListing, CancellationToken, Task> onListing)
    {
        var listing = Parse(channel, data);
        if (listing == null)
        {
            return;
        }

        await _dispatchGate.WaitAsync();
        try
        {
            await onListing(listing, CancellationToken.None);
        }
        finally
        {
            _dispatchGate.Release();
        }
    }

    private FeedListing? Parse(Channel channel, ReadOnlyMemory<byte> data)
    {
        if (TmFeedFrame.Read(data) is not { } frame ||
            !_names.TryGetValue(channel.Game, out var map) ||
            !map.TryGetValue(frame.NameId, out var hashName))
        {
            return null;
        }

        if (!_watched.TryGetValue(channel, out var watched) || !watched.Contains(hashName))
        {
            return null;
        }

        return new FeedListing(
            OperatorId.Tm,
            new ItemRef(hashName, null, channel.Game.ToString()),
            TmUnits.FromUnits(frame.PriceUnits, channel.Currency),
            channel.Currency);
    }

    private static Game GameOf(ItemRef item) =>
        Enum.TryParse<Game>(item.OperatorRef, ignoreCase: true, out var game) && Enum.IsDefined(game) ? game : Game.Cs2;

    // One subscription's worth of the venue. TM names a channel after a game and a currency, so a frame means nothing
    // without both.
    private sealed record Channel(Game Game, Currency Currency);
}