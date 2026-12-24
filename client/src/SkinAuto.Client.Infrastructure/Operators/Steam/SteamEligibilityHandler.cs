using Microsoft.Extensions.Logging;
using System.Net;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// Steam gates its market and inventory pages behind /market/eligibilitycheck/, which answers with a short-lived
// webTradeEligibility cookie and a redirect back to wherever you were going. The Steam Market probes watched that bounce between the two
// forever and recorded it as a Steam quirk to steer around; the cause was ours. This client runs with UseCookies off, so
// the one cookie the gate exists to hand out was being dropped and the target redirected straight back.
//
// So the gate is passed explicitly and the request replayed with what it granted. Nothing is cached: the cookie carries
// Max-Age=30, which would make a store stale more often than not, and the wallet's own 30s cache already amortises the
// extra request.
internal sealed class SteamEligibilityHandler(SteamEligibilityCache eligibility, ILogger<SteamEligibilityHandler> logger) : DelegatingHandler
{
    private const string Gate = "/market/eligibilitycheck/";

    private const string Verdict = "webTradeEligibility=";

    private const string Login = "steamLoginSecure=";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);

        // Only a bodiless request is replayed: content cannot be relied on to survive a second send, and every read this
        // adapter makes is a GET. A write that trips the gate reports the redirect instead, which is the honest outcome.
        if (GateFrom(request, response) is not { } gate || request.Content is not null)
        {
            return response;
        }

        var granted = await PassAsync(gate, request, cancellationToken);
        if (granted.Count == 0)
        {
            logger.EligibilityGateGrantedNothing(gate.ToString());
            return response;
        }

        logger.EligibilityGatePassed(string.Join(", ", granted.Select(c => c.Split('=')[0])));
        Record(request, granted);
        response.Dispose();
        return await base.SendAsync(Replay(request, granted), cancellationToken);
    }

    // The cookie is not only the key to the replay: it is the only statement Steam makes about whether this account may
    // trade or sell at all, so readiness reads it here rather than discovering the refusal on a user's first listing.
    private void Record(HttpRequestMessage request, List<string> granted)
    {
        if (granted.FirstOrDefault(c => c.StartsWith(Verdict, StringComparison.OrdinalIgnoreCase)) is not { } cookie
            || SteamEligibility.FromCookie(cookie[Verdict.Length..]) is not { } verdict
            || Account(request) is not { } steamId)
        {
            return;
        }

        eligibility.Set(steamId, verdict);
        if (!verdict.Allowed)
        {
            logger.NotMarketEligible(verdict.AllowedAt?.ToString("u") ?? "unstated");
        }
    }

    // Resolved against the request, because Steam answers with an absolute URL and a relative one is equally legal. Only
    // followed on the same host: the request carries the user's session, and a redirect naming somewhere else is not a
    // reason to hand that session to somewhere else.
    private static Uri? GateFrom(HttpRequestMessage request, HttpResponseMessage response)
    {
        if (response.StatusCode is not (>= HttpStatusCode.MovedPermanently and <= HttpStatusCode.PermanentRedirect)
            || response.Headers.Location is not { } location
            || request.RequestUri is not { } from
            || !Uri.TryCreate(from, location, out var gate))
        {
            return null;
        }

        return gate.AbsolutePath.Contains(Gate, StringComparison.OrdinalIgnoreCase)
            && string.Equals(gate.Host, from.Host, StringComparison.OrdinalIgnoreCase)
                ? gate
                : null;
    }

    // The gate is asked with the same session the bounced request carried, and only cookies we do not already send are
    // taken from it - Steam hands out a sessionid of its own here, and ours is the one the write path signs against.
    private async Task<List<string>> PassAsync(Uri gate, HttpRequestMessage bounced, CancellationToken cancellationToken)
    {
        using var check = new HttpRequestMessage(HttpMethod.Get, gate);
        var cookie = Cookie(bounced);
        if (cookie is not null)
        {
            check.Headers.TryAddWithoutValidation("Cookie", cookie);
        }

        using var response = await base.SendAsync(check, cancellationToken);
        if (!response.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            return [];
        }

        var known = Names(cookie);
        return [.. setCookies
            .Select(static value => value.Split(';')[0].Trim())
            .Where(pair => pair.Contains('=', StringComparison.Ordinal) && !known.Contains(pair.Split('=')[0]))];
    }

    private static HttpRequestMessage Replay(HttpRequestMessage original, List<string> granted)
    {
        var replay = new HttpRequestMessage(original.Method, original.RequestUri);
        foreach (var header in original.Headers.Where(h => h.Key != "Cookie"))
        {
            replay.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        var cookies = Cookie(original) is { } existing ? new List<string> { existing } : [];
        cookies.AddRange(granted);
        replay.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", cookies));
        return replay;
    }

    // Whose verdict this is. One pipeline serves every profile, so the account cannot come from DI - but it is already on
    // the wire: steamLoginSecure is the id and the access token joined by an escaped "||".
    private static ulong? Account(HttpRequestMessage request) =>
        (Cookie(request) ?? string.Empty).Split(';')
            .Select(static pair => pair.Trim())
            .FirstOrDefault(static pair => pair.StartsWith(Login, StringComparison.Ordinal)) is { } login
        && ulong.TryParse(Uri.UnescapeDataString(login[Login.Length..]).Split("||")[0], out var steamId)
            ? steamId
            : null;

    private static string? Cookie(HttpRequestMessage request) =>
        request.Headers.TryGetValues("Cookie", out var values) ? string.Join("; ", values) : null;

    private static HashSet<string> Names(string? cookie) =>
        [.. (cookie ?? string.Empty).Split(';')
            .Select(static pair => pair.Trim().Split('=')[0])
            .Where(static name => name.Length > 0)];
}