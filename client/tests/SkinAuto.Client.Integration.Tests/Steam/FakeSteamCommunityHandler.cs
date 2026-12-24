using SkinAuto.Client.Infrastructure.Steam;
using System.Globalization;
using System.Net;
using System.Text.Json;

namespace SkinAuto.Client.Integration.Tests.Steam;

// Stubs steamcommunity.com/mobileconf getlist + ajaxop for SteamConfirmations. Case-insensitive JSON (the
// SteamCommunityClient uses Web options), so lowercase keys deserialize fine.
public sealed class FakeSteamCommunityHandler : HttpMessageHandler
{
    public List<PendingConf> Pending { get; } = [];

    public bool ListSuccess { get; set; } = true;

    // How many getlist calls answer needauth, Steam's reply to a session it no longer honours.
    public int NeedAuthResponses { get; set; }

    public bool ListUnreachable { get; set; }

    // When set, getlist checks the k signature against this secret, as Steam does, instead of trusting ListSuccess.
    public string? ExpectedIdentitySecret { get; set; }

    public bool ConfirmResult { get; set; } = true;

    public string ProfileName { get; set; } = "TestProfile";

    public string AvatarUrl { get; set; } = "https://avatars.example/abc_full.jpg";

    public string? LastOp { get; private set; }

    // Set to refuse a trade-offer write the way Steam does - a strError string and no offer id.
    public string? TradeOfferError { get; set; }

    // Set to answer a trade-offer write with a status instead of a body, which is what Steam does when the item cannot
    // go into an offer at all - a 500, with HTML, and no strError anywhere.
    public HttpStatusCode? TradeOfferStatus { get; set; }

    public string SentTradeOfferId { get; set; } = "77001";

    public bool SendNeedsConfirmation { get; set; } = true;

    // Null answers an accept the way Steam did live on 2026-10-03: no trade id, no strError, offer left open.
    public string? AcceptedTradeId { get; set; } = "5001";

    public string? LastTradeOfferForm { get; private set; }

    public string? LastReferer { get; private set; }

    private readonly Dictionary<string, int> _calls = [];

    public int CallsTo(string segment) => _calls.GetValueOrDefault(segment);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.Contains("getlist", StringComparison.Ordinal))
        {
            _calls["getlist"] = CallsTo("getlist") + 1;
            if (ListUnreachable)
            {
                throw new HttpRequestException("Steam is unreachable.");
            }

            if (NeedAuthResponses > 0)
            {
                NeedAuthResponses--;
                return Json(JsonSerializer.Serialize(new { success = false, needauth = true }));
            }

            var signed = ExpectedIdentitySecret is not { } secret
                || QueryValue(request.RequestUri!, "k") == SteamGuard.GenerateConfirmationHash(
                    secret, long.Parse(QueryValue(request.RequestUri!, "t")!, CultureInfo.InvariantCulture), "list");
            var conf = Pending.Select(p => new Dictionary<string, object?>
            {
                ["id"] = p.Id,
                ["type"] = p.Type,
                ["creator_id"] = p.CreatorId,
                ["nonce"] = p.Nonce,
            }).ToList();
            return Json(JsonSerializer.Serialize(new { success = ListSuccess && signed, conf }));
        }

        if (path.Contains("ajaxop", StringComparison.Ordinal))
        {
            _calls["ajaxop"] = CallsTo("ajaxop") + 1;
            LastOp = QueryValue(request.RequestUri!, "op");
            return Json(JsonSerializer.Serialize(new { success = ConfirmResult }));
        }

        if (path.Contains("/tradeoffer/", StringComparison.Ordinal))
        {
            var segment = path switch
            {
                _ when path.Contains("/new/send", StringComparison.Ordinal) => "send",
                _ when path.EndsWith("/accept", StringComparison.Ordinal) => "accept",
                _ => "cancel",
            };
            _calls[segment] = CallsTo(segment) + 1;
            LastTradeOfferForm = request.Content?.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
            LastReferer = request.Headers.Referrer?.ToString();

            if (TradeOfferStatus is { } status)
            {
                // RequestMessage matters: Refit reads it to build the ApiException, and without it throws something else.
                return Task.FromResult(new HttpResponseMessage(status)
                {
                    Content = new StringContent("<html/>"),
                    RequestMessage = request,
                });
            }

            if (TradeOfferError is { } error)
            {
                return Json(JsonSerializer.Serialize(new { strError = error }));
            }

            return Json(segment switch
            {
                "send" => JsonSerializer.Serialize(new { tradeofferid = SentTradeOfferId, needs_mobile_confirmation = SendNeedsConfirmation }),
                "accept" => AcceptedTradeId is { } tradeId ? JsonSerializer.Serialize(new { tradeid = tradeId }) : "{}",
                _ => JsonSerializer.Serialize(new { needs_mobile_confirmation = SendNeedsConfirmation }),
            });
        }

        if (path.Contains("/profiles/", StringComparison.Ordinal))
        {
            _calls["profiles"] = CallsTo("profiles") + 1;
            return Xml($"<profile><steamID><![CDATA[{ProfileName}]]></steamID><avatarFull><![CDATA[{AvatarUrl}]]></avatarFull></profile>");
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private static string? QueryValue(Uri uri, string key)
    {
        foreach (var part in uri.Query.TrimStart('?').Split('&'))
        {
            var eq = part.IndexOf('=');
            if (eq > 0 && Uri.UnescapeDataString(part[..eq]) == key)
            {
                return Uri.UnescapeDataString(part[(eq + 1)..]);
            }
        }

        return null;
    }

    private static Task<HttpResponseMessage> Json(string body) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });

    private static Task<HttpResponseMessage> Xml(string body) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });

    public sealed record PendingConf(string Id, int Type, string CreatorId, string Nonce);
}