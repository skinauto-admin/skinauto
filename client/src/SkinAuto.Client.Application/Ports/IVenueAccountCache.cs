namespace SkinAuto.Client.Application.Ports;

// A venue adapter holding account-scoped state outside the database - a wallet, a fee schedule, a tick. Dropped on an
// account switch: the previous account's wallet is not the new one's, and pricing against a stale one spends real money.
public interface IVenueAccountCache
{
    void Clear();
}