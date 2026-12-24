using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Infrastructure.Steam;

// market.csgo.com takes the Steam session's own access token, which the session manager already renews before it expires.
// Steam stopped handing out a separate webapi_token (ajaxgetasyncconfig answers an HTML page, signed in or not).
internal sealed class SteamTokenProvider(ISteamSessionManager session) : ISteamTokenProvider
{
    public Task<string?> GetTokenAsync(CancellationToken cancellationToken = default) => session.GetAccessTokenAsync(cancellationToken);

    public Task<bool> IsConnectedAsync(CancellationToken cancellationToken = default) => session.HasSessionAsync(cancellationToken);
}