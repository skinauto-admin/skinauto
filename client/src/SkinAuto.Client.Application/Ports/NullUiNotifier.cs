namespace SkinAuto.Client.Application.Ports;

internal sealed class NullUiNotifier : IUiNotifier
{
    public void BotStatusChanged(Guid profileId)
    {
    }

    public void BuyItemsChanged(Guid profileId)
    {
    }

    public void SellItemsChanged(Guid profileId)
    {
    }

    public void ActivityChanged()
    {
    }

    public void BalanceChanged()
    {
    }

    public void SteamStatusChanged()
    {
    }

    public void UpdateChanged()
    {
    }
}