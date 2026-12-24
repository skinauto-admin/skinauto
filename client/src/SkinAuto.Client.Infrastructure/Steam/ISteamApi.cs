using Refit;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SkinAuto.Client.Infrastructure.Steam;

internal interface ISteamApi
{
    [Get("/mobileconf/getlist")]
    Task<ConfListResponse> GetConfirmationsAsync([Header("Cookie")] string cookie, string p, string a, string k, long t, string m, string tag, CancellationToken cancellationToken);

    [Get("/mobileconf/ajaxop")]
    Task<ConfOpResponse> SendConfirmationOpAsync([Header("Cookie")] string cookie, string op, string p, string a, string k, long t, string m, string tag, string cid, string ck, CancellationToken cancellationToken);

    // Legacy form POSTs, like the market's sell/buy-order pair. Steam checks the sessionid field against the sessionid
    // cookie, and rejects all three outright without a Referer pointing at the trade-offer page - it is not optional here
    // the way it is on the market endpoints.
    [Post("/tradeoffer/new/send")]
    Task<SendOfferResponse> SendTradeOfferAsync(
        [Header("Cookie")] string cookie,
        [Header("Referer")] string referer,
        [Body(BodySerializationMethod.UrlEncoded)] IDictionary<string, object> form,
        CancellationToken cancellationToken);

    [Post("/tradeoffer/{tradeOfferId}/cancel")]
    Task<CancelOfferResponse> CancelTradeOfferAsync(
        [Header("Cookie")] string cookie,
        string tradeOfferId,
        [Body(BodySerializationMethod.UrlEncoded)] IDictionary<string, object> form,
        CancellationToken cancellationToken);

    [Post("/tradeoffer/{tradeOfferId}/accept")]
    Task<AcceptOfferResponse> AcceptTradeOfferAsync(
        [Header("Cookie")] string cookie,
        [Header("Referer")] string referer,
        string tradeOfferId,
        [Body(BodySerializationMethod.UrlEncoded)] IDictionary<string, object> form,
        CancellationToken cancellationToken);
}

internal sealed class AcceptOfferResponse
{
    [JsonPropertyName("tradeid")]
    public string? TradeId { get; set; }

    [JsonPropertyName("strError")]
    public string? Error { get; set; }

    [JsonPropertyName("needs_mobile_confirmation")]
    public bool NeedsMobileConfirmation { get; set; }

    [JsonPropertyName("needs_email_confirmation")]
    public bool NeedsEmailConfirmation { get; set; }
}

internal sealed class SendOfferResponse
{
    [JsonPropertyName("tradeofferid")]
    public string? TradeOfferId { get; set; }

    [JsonPropertyName("needs_mobile_confirmation")]
    public bool NeedsMobileConfirmation { get; set; }

    [JsonPropertyName("strError")]
    public string? Error { get; set; }
}

internal sealed class CancelOfferResponse
{
    [JsonPropertyName("strError")]
    public string? Error { get; set; }
}

internal sealed class ConfListResponse
{
    public bool Success { get; set; }

    // Steam's "the session is the problem, not the signature" flag; success is false either way.
    public bool NeedAuth { get; set; }

    public List<ConfEntry>? Conf { get; set; }
}

internal sealed class ConfEntry
{
    public string? Id { get; set; }

    public int Type { get; set; }

    [JsonPropertyName("creator_id")]
    public string? CreatorId { get; set; }

    public string? Nonce { get; set; }

    public string? Headline { get; set; }

    public List<string>? Summary { get; set; }

    public string? Icon { get; set; }

    [JsonPropertyName("creation_time")]
    public long CreationTime { get; set; }
}

internal sealed class ConfOpResponse
{
    public bool Success { get; set; }
}