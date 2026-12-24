using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Profiles;
using System.Collections.Concurrent;

namespace SkinAuto.Client.Infrastructure.Operators;

// Presence is per profile because it is per market account: one profile trading does not make another's account online,
// and pinging on its behalf would tell the market a seller is there to fill trades nobody is watching.
internal sealed class OperatorPresenceWorker(ProfileRuntimes runtimes, TimeProvider time, ILogger<OperatorPresenceWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PingEvery = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(30);
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastPing = new();
    private readonly ConcurrentDictionary<Guid, HashSet<OperatorId>> _online = new();
    private readonly ConcurrentDictionary<Guid, HashSet<OperatorId>> _warned = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await TickAsync(stoppingToken);
            try
            {
                await Task.Delay(Poll, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    internal Task TickAsync(CancellationToken cancellationToken) =>
        runtimes.ForEachAsync(services => TickProfileAsync(services, cancellationToken), cancellationToken);

    private async Task TickProfileAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var profileId = services.GetRequiredService<ProfileScope>().Require();
        var status = services.GetRequiredService<IBotState>().Current;

        if (time.GetUtcNow() - _lastPing.GetValueOrDefault(profileId, DateTimeOffset.MinValue) < PingEvery)
        {
            return;
        }

        try
        {
            var registry = services.GetRequiredService<IOperatorRegistry>();
            // Configured venues, not only the ones with items in play: market.csgo only serves its copy of the inventory
            // and calls the account ready while it holds a Steam token, and the only thing that hands it one is this ping.
            // Gating that on trading left a configured venue with nothing to list and no way to become ready.
            var configs = services.GetRequiredService<OperatorConfigs>();
            var targets = new HashSet<OperatorId>();
            foreach (var op in registry.All.Where(o => o is IOperatorPresence))
            {
                if ((await configs.ForAsync(op, cancellationToken)).Enabled)
                {
                    targets.Add(op.Id);
                }
            }

            var trading = status.IsTrading
                ? await ActiveOperatorsAsync(
                    status,
                    services.GetRequiredService<IBuyItemStore>(),
                    services.GetRequiredService<ISellItemStore>(),
                    cancellationToken)
                : new HashSet<OperatorId>();
            targets.UnionWith(trading);

            if (targets.Count == 0)
            {
                return;
            }

            var purchases = services.GetRequiredService<IPurchaseLogStore>();
            var state = services.GetRequiredService<PresenceState>();
            var online = _online.GetOrAdd(profileId, _ => []);
            var warned = _warned.GetOrAdd(profileId, _ => []);
            var reachedMarket = false;
            foreach (var id in targets)
            {
                if (registry.Get(id) is not IOperatorPresence presence)
                {
                    continue;
                }

                // Per venue, so a venue that has no credentials yet - which throws rather than answering - cannot stop the
                // ping for the venue that does.
                try
                {
                    // Recorded so the venue's card can tell "not pinged yet" from "pinged and failed" - only the second is
                    // a fault worth showing, and until the ping runs there is nothing to report.
                    var previous = state.Last(id)?.Result;
                    var ping = await presence.GoOnlineAsync(cancellationToken);
                    reachedMarket |= ping.Result != PresenceResult.SteamUnavailable;
                    // A first doubtful refusal counts for nothing yet (see PresenceState), so there is nothing to report either way.
                    if (state.Record(id, ping)?.Result is not { } result)
                    {
                        continue;
                    }

                    var reachable = result == PresenceResult.Online;
                    if (reachable)
                    {
                        warned.Remove(id);
                        if (online.Add(id))
                        {
                            await purchases.AddAsync(
                                PurchaseLog.CreateVenuePresence(id, PurchaseStatus.WentOnline, DateTimeOffset.UtcNow), cancellationToken);
                        }
                    }
                    else
                    {
                        // Also when it never came online at all: a first ping that fails leaves nothing in the online set
                        // to remove, which is exactly the case the user needs told about. Keyed on the change so a venue
                        // that stays broken is reported once rather than every three minutes.
                        if (online.Remove(id) || previous != result)
                        {
                            await purchases.AddAsync(
                                PurchaseLog.CreateVenuePresence(id, PurchaseStatus.OnlineFailed, DateTimeOffset.UtcNow), cancellationToken);
                        }

                        // A toast says trading is paused, which is only true for a venue this profile is buying or selling
                        // on - a second profile with no Steam yet toasted on every launch with nothing running. Tracked
                        // apart from the row because a venue already failing when trading starts has no change left to
                        // key on, and is the case that most needs the toast.
                        if (trading.Contains(id) && warned.Add(id))
                        {
                            await NotifyOfflineAsync(services, result, cancellationToken);
                        }
                    }

                    logger.Pinged(id, reachable);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    logger.PingFailed(e);
                }
            }

            // The three minutes are the market's ping throttle. A ping that stopped short of it - no Steam session yet, no
            // key yet - owes it nothing, so the next poll tries again: otherwise connecting Steam left the card saying
            // "can't see your Steam session" for up to three minutes after it was fixed.
            if (reachedMarket)
            {
                _lastPing[profileId] = time.GetUtcNow();
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.PingFailed(e);
        }
    }

    internal static async Task<IReadOnlySet<OperatorId>> ActiveOperatorsAsync(
        BotStatus status, IBuyItemStore buyItems, ISellItemStore sellItems, CancellationToken cancellationToken)
    {
        var operators = new HashSet<OperatorId>();
        if (status.Buying)
        {
            operators.UnionWith((await buyItems.ListEnabledAsync(cancellationToken)).Where(i => i.IsActive).Select(i => i.ToKey().Operator));
        }

        if (status.Selling)
        {
            operators.UnionWith((await sellItems.ListEnabledAsync(cancellationToken)).Where(i => i.IsActive).Select(i => i.ToKey().Operator));
        }

        return operators;
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);

        await runtimes.ForEachAsync(
            services => GoOfflineAsync(services, services.GetRequiredService<ProfileScope>().Require(), cancellationToken),
            cancellationToken);
    }

    private static async Task NotifyOfflineAsync(
        IServiceProvider services, PresenceResult result, CancellationToken cancellationToken)
    {
        if (!(await services.GetRequiredService<ISettingsStore>().GetAsync(cancellationToken)).NotificationsEnabled)
        {
            return;
        }

        services.GetRequiredService<IDesktopNotifier>().Notify(
            "Market can't see you online",
            result == PresenceResult.SteamUnavailable
                ? "market.com needs your Steam session and the app has none. Reconnect Steam - trading there is paused until it does."
                : "market.com refused the app's online ping, so it won't trade there until that clears.");
    }

    private async Task GoOfflineAsync(IServiceProvider services, Guid profileId, CancellationToken cancellationToken)
    {
        if (!_online.TryGetValue(profileId, out var online) || online.Count == 0)
        {
            return;
        }

        var registry = services.GetRequiredService<IOperatorRegistry>();
        foreach (var id in online)
        {
            try
            {
                if (registry.Get(id) is IOperatorPresence presence)
                {
                    await presence.GoOfflineAsync(cancellationToken);
                    logger.WentOffline(id);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.OfflineFailed(id, e);
            }
        }

        online.Clear();
    }
}