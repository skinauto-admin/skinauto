using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Profiles;

namespace SkinAuto.Client.Infrastructure.Operators;

internal sealed class OperatorFeedWorker(
    IServiceScopeFactory scopeFactory,
    ProfileRuntimes runtimes,
    ILogger<OperatorFeedWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(5);
    private readonly HashSet<OperatorId> _wantsFeed = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Tick);
        try
        {
            await TickAsync(stoppingToken);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await TickAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected on shutdown; fall through to the cleanup in finally.
        }
        finally
        {
            await StopAllAsync();
        }
    }

    // A failed tick must not take the app down with it. This is a BackgroundService, so an escaping exception stops the
    // host - which is how a feed that could not be reached once turned into an app that would not start.
    private async Task TickAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SyncAsync(cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.SyncFailed(e);
        }
    }

    private async Task SyncAsync(CancellationToken cancellationToken)
    {
        // Nobody signed in yet, so there is no profile to resolve a venue from - and discovering which venues exist
        // resolves per-profile services, because a venue holds this profile's wallet and session. Workers start before
        // the session is restored, so this is the ordinary state for the first ticks of every run, not an error.
        var live = await runtimes.LiveAsync(cancellationToken);
        if (live.Count == 0)
        {
            await StopAllAsync();
            return;
        }

        // Opened on the oldest live profile rather than on whichever one is being viewed: during a session restore the
        // account is set before the viewed profile is, and a plain scope in that window has nothing to open on.
        using var scope = new ProfileScopeFactory(scopeFactory, live[0]).CreateScope();
        var feeds = Feeds(scope.ServiceProvider);
        var wanted = await runtimes.ForEachAsync(
            async services => (
                Profile: services.GetRequiredService<ProfileScope>().Require(),
                Wanted: await WantedAsync(services, feeds, cancellationToken)),
            cancellationToken);

        foreach (var feed in feeds)
        {
            var interested = wanted.Where(w => w.Wanted.ContainsKey(feed.Operator)).ToList();
            await SyncFeedAsync(
                feed,
                interested.Count == 0
                    ? FeedWatchlist.Nothing
                    // The oldest interested profile opens the connection. ProfileRuntimes hands them back in creation
                    // order, so the same profile keeps it across ticks rather than the credential changing under a live
                    // socket every time somebody else starts buying.
                    : new FeedWatchlist(
                        interested[0].Profile,
                        [.. interested.SelectMany(p => p.Wanted[feed.Operator]).Distinct()]),
                cancellationToken);
        }
    }

    private async Task SyncFeedAsync(IOperatorFeed feed, FeedWatchlist watchlist, CancellationToken cancellationToken)
    {
        if (watchlist.Items.Count == 0)
        {
            await StopFeedAsync(feed, cancellationToken);
            return;
        }

        feed.SetWatched(watchlist);
        try
        {
            await feed.StartAsync(DispatchAsync, cancellationToken);
        }
        // A feed that will not start is not a venue failure: the poll loops carry on and the venue keeps trading, which is
        // why this logs and says nothing about the venue's health.
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.FeedStartFailed(e);
            return;
        }

        if (_wantsFeed.Add(feed.Operator))
        {
            logger.FeedStarted(watchlist.Items.Count);
        }
    }

    // What this profile would have the feed watch: nothing at all unless it is buying, has the live feed on, and the
    // venue has told us which currency its account prices in - a watch without one has no channel to listen on.
    private static async Task<Dictionary<OperatorId, IReadOnlyCollection<FeedWatch>>> WantedAsync(
        IServiceProvider services, IReadOnlyList<IOperatorFeed> feeds, CancellationToken cancellationToken)
    {
        var wanted = new Dictionary<OperatorId, IReadOnlyCollection<FeedWatch>>();
        if (!services.GetRequiredService<IBotState>().Current.Buying)
        {
            return wanted;
        }

        foreach (var feed in feeds)
        {
            if (await LiveFeedWantedAsync(services, feed, cancellationToken)
                && await CurrencyAsync(services, feed, cancellationToken) is { } currency
                && await WatchedAsync(services, feed, currency, cancellationToken) is { Count: > 0 } watched)
            {
                wanted[feed.Operator] = watched;
            }
        }

        return wanted;
    }

    private async Task StopFeedAsync(IOperatorFeed feed, CancellationToken cancellationToken)
    {
        await feed.StopAsync(cancellationToken);
        if (_wantsFeed.Remove(feed.Operator))
        {
            logger.FeedStopped();
        }
    }

    private async Task StopAllAsync()
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            foreach (var feed in Feeds(scope.ServiceProvider))
            {
                try { await feed.StopAsync(CancellationToken.None); } catch { /* best-effort */ }
            }
        }
        catch
        {
            // Shutting down: a scope we can no longer build has nothing left to stop.
        }
    }

    // Capability discovery, not a registration: a venue that streams says so by implementing the port.
    private static IReadOnlyList<IOperatorFeed> Feeds(IServiceProvider services) =>
        [.. services.GetRequiredService<IOperatorRegistry>().All.OfType<IOperatorFeed>()];

    private static async Task<bool> LiveFeedWantedAsync(IServiceProvider services, IOperatorFeed feed, CancellationToken cancellationToken)
    {
        var operators = services.GetRequiredService<IOperatorRegistry>();
        var config = await services.GetRequiredService<OperatorConfigs>()
            .ForAsync(operators.Get(feed.Operator), cancellationToken);
        return config.Enabled && config.LiveFeedEnabled;
    }

    private static Task<Currency?> CurrencyAsync(IServiceProvider services, IOperatorFeed feed, CancellationToken cancellationToken) =>
        services.GetRequiredService<AccountCurrencySync>()
            .EnsureAsync(services.GetRequiredService<IOperatorRegistry>().Get(feed.Operator), cancellationToken);

    // Only this venue's items: another operator's watch list would just be filtered out on the wire.
    private static async Task<IReadOnlyCollection<FeedWatch>> WatchedAsync(
        IServiceProvider services, IOperatorFeed feed, Currency currency, CancellationToken cancellationToken)
    {
        var enabled = await services.GetRequiredService<IBuyItemStore>().ListEnabledAsync(cancellationToken);
        return [.. enabled.Where(w => w.Operator == feed.Operator).Select(w => new FeedWatch(w.ToRef(), currency))];
    }

    // Offered to every profile: the listing is the venue's, and which profiles want it is each profile's own answer.
    private Task DispatchAsync(FeedListing listing, CancellationToken cancellationToken) =>
        runtimes.ForEachAsync(
            services => services.GetRequiredService<BuyCoordinator>().OnListingAsync(listing, cancellationToken),
            cancellationToken);
}