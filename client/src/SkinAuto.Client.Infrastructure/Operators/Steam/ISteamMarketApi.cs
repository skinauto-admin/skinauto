using Refit;
using System.Text.Json.Serialization;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

internal interface ISteamMarketApi
{
    // The new market's read envelope: q names the action, qp carries its arguments as a JSON array. Keyed by appid and
    // hash name alone - there is no item_nameid any more, so a quote is one request with nothing to look up first.
    [Get("/market/orderbook")]
    [Headers("x-valve-action-type: queryAction")]
    Task<OrderBookEnvelope> GetOrderBookAsync(
        [Header("Cookie")] string cookie, string q, string qp, CancellationToken cancellationToken);

    [Get("/inventory/{steamId}/{appId}/{context}")]
    Task<InventoryPage> GetInventoryAsync(
        [Header("Cookie")] string cookie,
        ulong steamId,
        int appId,
        int context,
        [AliasAs("l")] string language,
        int count,
        [AliasAs("start_assetid")] string? startAssetId,
        CancellationToken cancellationToken);

    // HTML, deliberately: the wallet is inlined in the page and no JSON endpoint states the tick or the fee split.
    // /profiles/{id}/ rather than /my/, because /my/ is a redirect and this client does not follow those.
    [Get("/profiles/{steamId}/inventory/")]
    Task<string> GetInventoryPageAsync([Header("Cookie")] string cookie, ulong steamId, CancellationToken cancellationToken);

    // The account's own listings, buy orders and history. Each is one action on the query layer, under the header the new
    // market page itself sends; qp is [start, count, ...args] and Steam rejects any window but 50.
    [Get("/market/actions")]
    [Headers("x-valve-request-type: queryAction")]
    Task<UserQueryEnvelope<MyListingEntry>> QueryMyListingsAsync(
        [Header("Cookie")] string cookie, string q, string qp, CancellationToken cancellationToken);

    [Get("/market/actions")]
    [Headers("x-valve-request-type: queryAction")]
    Task<UserQueryEnvelope<MyBuyOrderEntry>> QueryMyBuyOrdersAsync(
        [Header("Cookie")] string cookie, string q, string qp, CancellationToken cancellationToken);

    [Get("/market/actions")]
    [Headers("x-valve-request-type: queryAction")]
    Task<UserQueryEnvelope<MyHistoryEntry>> QueryMyHistoryAsync(
        [Header("Cookie")] string cookie, string q, string qp, CancellationToken cancellationToken);

    // A legacy form POST, not the new query layer. Steam checks the sessionid field against the sessionid cookie, so
    // both have to come from the same credential.
    [Post("/market/createbuyorder/")]
    Task<CreateBuyOrderResponse> CreateBuyOrderAsync(
        [Header("Cookie")] string cookie,
        [Body(BodySerializationMethod.UrlEncoded)] IDictionary<string, object> form,
        CancellationToken cancellationToken);

    [Post("/market/cancelbuyorder/")]
    Task<CancelBuyOrderResponse> CancelBuyOrderAsync(
        [Header("Cookie")] string cookie,
        [Body(BodySerializationMethod.UrlEncoded)] IDictionary<string, object> form,
        CancellationToken cancellationToken);

    // Both of these are the same query endpoint under different actions. QueryDescription takes positional args; the
    // listings query takes a single options object - Steam's own client builds them that way and neither accepts the other.
    [Get("/market/actions")]
    [Headers("x-valve-action-type: queryAction")]
    Task<DescriptionEnvelope> GetDescriptionAsync(
        [Header("Cookie")] string cookie, string q, string qp, CancellationToken cancellationToken);

    [Get("/market/actions")]
    [Headers("x-valve-action-type: queryAction")]
    Task<ListingsEnvelope> GetListingsAsync(
        [Header("Cookie")] string cookie, string q, string qp, CancellationToken cancellationToken);

    // Positional args like QueryDescription. The legacy /market/pricehistory/ answers the same question but is throttled to
    // 429 in practice, so this action is the only readable source - measured 2026-09-19.
    [Get("/market/actions")]
    [Headers("x-valve-action-type: queryAction")]
    Task<PriceHistoryEnvelope> GetPriceHistoryAsync(
        [Header("Cookie")] string cookie, string q, string qp, CancellationToken cancellationToken);

    // Selling was never ported to the new market: its Sell button iframes the legacy inventory page, so both of these are
    // legacy form-POSTs like the buy-order pair. price is the seller's NET, which is the one write in this venue that
    // converts out of the gross the domain prices in.
    [Post("/market/sellitem/")]
    Task<SellItemResponse> SellItemAsync(
        [Header("Cookie")] string cookie,
        [Body(BodySerializationMethod.UrlEncoded)] IDictionary<string, object> form,
        CancellationToken cancellationToken);

    [Post("/market/removelisting/{listingId}")]
    Task<string> RemoveListingAsync(
        [Header("Cookie")] string cookie,
        string listingId,
        [Body(BodySerializationMethod.UrlEncoded)] IDictionary<string, object> form,
        CancellationToken cancellationToken);

    [Post("/market/buylisting/{listingId}")]
    Task<BuyListingResponse> BuyListingAsync(
        [Header("Cookie")] string cookie,
        string listingId,
        [Body(BodySerializationMethod.UrlEncoded)] IDictionary<string, object> form,
        CancellationToken cancellationToken);
}

internal sealed class OrderBookEnvelope
{
    public OrderBookResult? Data { get; set; }
}

internal sealed class OrderBookResult
{
    public bool Success { get; set; }

    public OrderBookData? Data { get; set; }
}

internal sealed class OrderBookData
{
    // Echoed on every authenticated read, and the only statement of what the prices beside it are denominated in.
    [JsonPropertyName("eCurrency")]
    public int Currency { get; set; }

    // Flat [price, quantity, price, quantity, ...] in minor units, quantity per level rather than cumulative.
    [JsonPropertyName("rgCompactBuyOrders")]
    public List<long>? BuyOrders { get; set; }

    [JsonPropertyName("rgCompactSellOrders")]
    public List<long>? SellOrders { get; set; }
}

internal sealed class InventoryPage
{
    public int Success { get; set; }

    // Absent entirely on an empty inventory, not an empty array.
    public List<InventoryAsset>? Assets { get; set; }

    public List<InventoryDescription>? Descriptions { get; set; }

    [JsonPropertyName("more_items")]
    public int MoreItems { get; set; }

    [JsonPropertyName("last_assetid")]
    public string? LastAssetId { get; set; }
}

internal sealed class InventoryAsset
{
    [JsonPropertyName("assetid")]
    public string? AssetId { get; set; }

    [JsonPropertyName("classid")]
    public string? ClassId { get; set; }

    [JsonPropertyName("instanceid")]
    public string? InstanceId { get; set; }
}

// Steam sends one description per (classid, instanceid) and every asset points at one, so the name and the two lock
// flags are joined on rather than repeated per copy.
internal sealed class InventoryDescription
{
    [JsonPropertyName("classid")]
    public string? ClassId { get; set; }

    [JsonPropertyName("instanceid")]
    public string? InstanceId { get; set; }

    [JsonPropertyName("market_hash_name")]
    public string? MarketHashName { get; set; }

    // The path into Steam's economy CDN, and the only way to address this item's picture.
    [JsonPropertyName("icon_url")]
    public string? IconUrl { get; set; }

    public int Tradable { get; set; }

    public int Marketable { get; set; }
}