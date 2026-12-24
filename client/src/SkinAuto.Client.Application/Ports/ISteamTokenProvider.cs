namespace SkinAuto.Client.Application.Ports;

public interface ISteamTokenProvider
{
    Task<string?> GetTokenAsync(CancellationToken cancellationToken = default);

    Task<bool> IsConnectedAsync(CancellationToken cancellationToken = default);
}