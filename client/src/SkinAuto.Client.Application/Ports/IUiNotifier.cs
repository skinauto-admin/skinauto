namespace SkinAuto.Client.Application.Ports;

public interface IUiNotifier
{
    // Named, because there are several: a change in one profile must not have the client replace the status of the
    // profile it is looking at.
    void BotStatusChanged(Guid profileId);

    // Per profile for the same reason: the rules on screen belong to the profile being viewed.
    void BuyItemsChanged(Guid profileId);

    void SellItemsChanged(Guid profileId);

    void ActivityChanged();

    void BalanceChanged();

    void SteamStatusChanged();

    void UpdateChanged();
}