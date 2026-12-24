namespace SkinAuto.Client.Application.Ports;

// The unattended MobileApp-audience Steam session for Sending: stores the ~200-day refresh_token and mints
// short-lived access_tokens on demand. Separate from the market's web session.
public interface ISteamSessionManager
{
    Task<bool> HasSessionAsync(CancellationToken cancellationToken = default);

    Task<ulong?> GetSteamIdAsync(CancellationToken cancellationToken = default);

    Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken = default);

    Task StoreSessionAsync(ulong steamId, string refreshToken, string accessToken, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);

    void Invalidate();
}