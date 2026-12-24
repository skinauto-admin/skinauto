using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Ports.Operators;

// A push feed of new listings. The operator owns everything venue-shaped about it: which channels exist, whatever lookup
// table the wire format needs, and reconnecting when any of that changes.
public interface IOperatorFeed
{
    OperatorId Operator { get; }

    bool IsConnected { get; }

    // Ensures the feed is running for the current watched set. Safe to call repeatedly: it connects when it is not
    // running, reconnects when what it should be listening to has changed, and otherwise does nothing. A venue that is
    // not ready to stream yet simply stays disconnected instead of throwing.
    Task StartAsync(Func<FeedListing, CancellationToken, Task> onListing, CancellationToken cancellationToken = default);

    // The items worth waking the bot for. Everything else on the wire is dropped before it reaches the handler.
    void SetWatched(FeedWatchlist watchlist);

    Task StopAsync(CancellationToken cancellationToken = default);
}

// One connection serves every profile, because the listings on it are the venue's and not an account's. So this is the
// union of every profile's watch list, and `Account` is only whose credentials open the connection - any profile trading
// on the venue will do, but naming one keeps it from being whoever the user happens to be looking at.
public sealed record FeedWatchlist(Guid Account, IReadOnlyCollection<FeedWatch> Items)
{
    public static readonly FeedWatchlist Nothing = new(Guid.Empty, []);
}

// The currency travels with the item because a venue's channels are per currency: two profiles watching the same item in
// different currencies are two subscriptions, not one.
public sealed record FeedWatch(ItemRef Item, Currency Currency);

// The operator stamps its own id and the currency the price is in: a listing has to name the venue it came from, because
// the item alone cannot, and a price is a bare number until something says what unit it is in.
public sealed record FeedListing(OperatorId Operator, ItemRef Item, decimal Price, Currency Currency);