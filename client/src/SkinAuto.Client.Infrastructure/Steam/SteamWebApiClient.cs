using Refit;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SkinAuto.Client.Infrastructure.Steam;

// api.steampowered.com's JSON services, authorised by the session's access token rather than a Web API key - this app
// never holds a key, and the token is the one the mobile session already mints.
internal sealed class SteamWebApiClient(HttpClient httpClient)
{
    private static readonly RefitSettings Settings =
        new(new SystemTextJsonContentSerializer(new JsonSerializerOptions(JsonSerializerDefaults.Web)));

    public ISteamWebApi Api { get; } = RestService.For<ISteamWebApi>(httpClient, Settings);
}

internal interface ISteamWebApi
{
    [Get("/IEconService/GetTradeOffer/v1/")]
    Task<GetTradeOfferResponse> GetTradeOfferAsync(
        [AliasAs("access_token")] string accessToken,
        [AliasAs("tradeofferid")] string tradeOfferId,
        CancellationToken cancellationToken);
}

internal sealed class GetTradeOfferResponse
{
    public GetTradeOfferBody? Response { get; set; }
}

internal sealed class GetTradeOfferBody
{
    public TradeOfferEntry? Offer { get; set; }
}

internal sealed class TradeOfferEntry
{
    [JsonPropertyName("tradeofferid")]
    public string? TradeOfferId { get; set; }

    [JsonPropertyName("accountid_other")]
    public uint AccountIdOther { get; set; }

    [JsonPropertyName("trade_offer_state")]
    public int State { get; set; }

    [JsonPropertyName("is_our_offer")]
    public bool IsOurOffer { get; set; }

    [JsonPropertyName("items_to_give")]
    public List<JsonElement>? ItemsToGive { get; set; }

    [JsonPropertyName("items_to_receive")]
    public List<JsonElement>? ItemsToReceive { get; set; }
}