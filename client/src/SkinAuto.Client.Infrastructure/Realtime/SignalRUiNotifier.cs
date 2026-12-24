using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;
using System.Collections.Concurrent;

namespace SkinAuto.Client.Infrastructure.Realtime;

// It no longer subscribes to the bot state - there is one per profile now, so each announces itself to this on the way
// in (see AddPerProfile<IBotState>).
internal sealed class SignalRUiNotifier(
    IHubContext<UpdatesHub, IUpdatesClient> hub,
    IViewedProfile viewed,
    TimeProvider time,
    ILogger<SignalRUiNotifier> logger) : IUiNotifier
{
    // One reconcile tick writes a log per sold item, so a batch of sales fired a push each and every client refetched
    // once per sale. Coalesced on the trailing edge: a later change supersedes an unsent one, and the client makes a
    // single request that already reflects the whole batch.
    private static readonly TimeSpan PushWindow = TimeSpan.FromMilliseconds(250);

    // Keyed by profile: every profile trades at once, so one shared counter had a background profile's change cancel the
    // unsent push for the profile on screen - which then sent nothing of its own, because it is not the viewed one.
    // And by topic, so a rule edit does not swallow the unsent status push of the same profile.
    private readonly ConcurrentDictionary<(Topic, Guid), long> _generations = new();

    private enum Topic
    {
        BotStatus,
        BuyItems,
        SellItems,
    }

    public void BotStatusChanged(Guid profileId) => Coalesce(Topic.BotStatus, profileId);

    public void BuyItemsChanged(Guid profileId) => Coalesce(Topic.BuyItems, profileId);

    public void SellItemsChanged(Guid profileId) => Coalesce(Topic.SellItems, profileId);

    public void ActivityChanged() => _ = SendAsync(c => c.ActivityChanged());

    public void BalanceChanged() => _ = SendAsync(c => c.BalanceChanged());

    public void SteamStatusChanged() => _ = SendAsync(c => c.SteamStatusChanged());

    public void UpdateChanged() => _ = SendAsync(c => c.UpdateChanged());

    private void Coalesce(Topic topic, Guid profileId) =>
        _ = PushAsync(topic, profileId, _generations.AddOrUpdate((topic, profileId), 1, (_, g) => g + 1));

    private async Task PushAsync(Topic topic, Guid profileId, long generation)
    {
        try
        {
            await Task.Delay(PushWindow, time);
            if (_generations.TryGetValue((topic, profileId), out var current) && current != generation)
            {
                return;
            }

            // The list carries a dot per profile, so any profile's change is news for it. The other signals are only
            // raised for the profile on screen: another's would have the client refetch what it is not looking at.
            if (topic == Topic.BotStatus)
            {
                await hub.Clients.All.ProfilesChanged();
            }

            if (viewed.Current != profileId)
            {
                return;
            }

            await (topic switch
            {
                Topic.BuyItems => hub.Clients.All.BuyItemsChanged(),
                Topic.SellItems => hub.Clients.All.SellItemsChanged(),
                _ => hub.Clients.All.BotStatusChanged(),
            });
        }
        catch (Exception e)
        {
            // Non-critical: the SPA still has a slow poll fallback if a push is dropped.
            logger.UiPushFailed(e);
        }
    }

    private async Task SendAsync(Func<IUpdatesClient, Task> push)
    {
        try
        {
            await push(hub.Clients.All);
        }
        catch (Exception e)
        {
            logger.UiPushFailed(e);
        }
    }
}