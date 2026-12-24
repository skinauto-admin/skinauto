namespace SkinAuto.Client.Application.Ports;

// Wipes every local store — buy items, settings, purchase history, cached dictionaries, and stored secrets.
public interface ILocalDataReset
{
    Task ClearAsync(CancellationToken cancellationToken = default);
}