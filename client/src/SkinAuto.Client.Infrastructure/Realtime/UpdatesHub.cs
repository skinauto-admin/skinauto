using Microsoft.AspNetCore.SignalR;

namespace SkinAuto.Client.Infrastructure.Realtime;

public interface IUpdatesClient
{
    // A signal, not a payload. It used to carry BotStatusView, which is the Application's read model and does not
    // serialise like the BotStatusResponse the endpoint returns - OperatorId went out as a number and Currency as an
    // object where the response sends names - so a push overwrote correctly shaped data with a shape the UI could not
    // read. The client refetches instead, which also means this no longer costs a status read per notification.
    Task BotStatusChanged();

    // Any profile's engine starting or stopping - the selector shows a running dot for each, so a change in one is news
    // for the list even when it is not the profile on screen.
    Task ProfilesChanged();

    Task BuyItemsChanged();

    Task SellItemsChanged();

    Task ActivityChanged();

    Task BalanceChanged();

    Task SteamStatusChanged();

    Task UpdateChanged();
}

internal sealed class UpdatesHub : Hub<IUpdatesClient>;