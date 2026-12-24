using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// The market reads run on the session the app already holds. The Steam Market probes verified this exact credential against the market
// itself: the stored refresh token is multi-audience, so the access token minted from it carries the `web` audience the
// Community Market checks. Nothing here logs in, mints a second session or stores a new secret.
internal sealed class SteamMarketSession(ISteamSessionManager sessions)
{
    public async Task<SteamMarketCredential?> TryGetAsync(CancellationToken cancellationToken = default)
    {
        var steamId = await sessions.GetSteamIdAsync(cancellationToken);
        var token = await sessions.GetAccessTokenAsync(cancellationToken);
        if (steamId is not { } id || token is not { Length: > 0 })
        {
            return null;
        }

        var sessionId = Guid.NewGuid().ToString("N");
        return new SteamMarketCredential(id, sessionId, Cookie(id, sessionId, token), token);
    }

    // mobileClient=android, the same marker the confirmation path sends. S1 dropped it on the reasoning that it announces
    // the phone app and so cannot be right for the market - which was a guess, and wrong: the access token this app holds
    // is minted from a mobile refresh token, and without the marker Steam answers /profiles/{id}/inventory/ with a 302 to
    // the login page while serving it anonymously. The credential the Steam Market probes verified against the live market carried it.
    // sessionid is ours to invent - Steam only ever checks it against the form field on a write, which is why the
    // credential carries it rather than burying it in the cookie string.
    private static string Cookie(ulong steamId, string sessionId, string accessToken) =>
        $"mobileClient=android; sessionid={sessionId}; steamLoginSecure={steamId}%7C%7C{Uri.EscapeDataString(accessToken)}";
}

internal sealed record SteamMarketCredential(ulong SteamId, string SessionId, string Cookie, string AccessToken);