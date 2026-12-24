using Refit;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

internal interface ITmApi
{
    [Get("/api/v2/get-money")]
    Task<GetMoneyResponse> GetMoneyAsync(string key, CancellationToken cancellationToken);

    [Get("/api/v2/get-my-steam-id")]
    Task<GetMySteamIdResponse> GetMySteamIdAsync(string key, CancellationToken cancellationToken);

    [Get("/api/v2/get-ws-token")]
    Task<GetWsTokenResponse> GetWsTokenAsync(string key, CancellationToken cancellationToken);

    [Get("/api/v2/buy")]
    Task<BuyResponse> BuyAsync(string key, [AliasAs("hash_name")] string hashName, int price, [AliasAs("custom_id")] string customId, CancellationToken cancellationToken);

    [Get("/api/v2/buy")]
    Task<BuyResponse> BuyByIdAsync(string key, [AliasAs("id")] string id, int price, [AliasAs("custom_id")] string customId, CancellationToken cancellationToken);

    [Get("/api/v2/get-buy-info-by-custom-id")]
    Task<BuyInfoResponse> GetBuyInfoAsync(string key, [AliasAs("custom_id")] string customId, CancellationToken cancellationToken);

    [Get("/api/v2/search-item-by-hash-name")]
    Task<SearchResponse> SearchAsync(string key, [AliasAs("hash_name")] string hashName, CancellationToken cancellationToken);

    // Every copy on offer, cheapest first and capped at 50 (extended=1 lifts the cap, at ~75KB a read for a common item).
    [Get("/api/v2/search-list-items-by-hash-name-all")]
    Task<OffersResponse> SearchOffersAsync(string key, [AliasAs("list_hash_name[]")] string hashName, CancellationToken cancellationToken);

    [Get("/api/v2/search-item-by-hash-name-specific")]
    Task<SearchResponse> SearchSpecificAsync(string key, [AliasAs("hash_name")] string hashName, string phase, CancellationToken cancellationToken);

    [Get("/api/v2/set-order")]
    Task<SetOrderResponse> SetOrderAsync(string key, [AliasAs("market_hash_name")] string hashName, string? phase, int count, int price, CancellationToken cancellationToken);

    [Get("/api/v2/get-orders")]
    Task<OrdersResponse> GetOrdersAsync(string key, int page, CancellationToken cancellationToken);

    [Get("/api/v2/delete-orders")]
    Task<DeleteOrdersResponse> DeleteOrdersAsync(string key, CancellationToken cancellationToken);

    [Get("/api/v2/test")]
    Task<TestResponse> TestAsync(string key, CancellationToken cancellationToken);

    [Post("/api/v2/ping-new")]
    Task<PingResponse> PingNewAsync(string key, [Body(BodySerializationMethod.Serialized)] PingNewBody body, CancellationToken cancellationToken);

    [Get("/api/v2/go-offline")]
    Task<GoOfflineResponse> GoOfflineAsync(string key, CancellationToken cancellationToken);

    [Get("/api/v2/get-orders-log")]
    Task<OrdersLogResponse> GetOrdersLogAsync(string key, int page, CancellationToken cancellationToken);

    // Every recent purchase by item_id, buy-order fills included (custom_id null), with its stage and the exact copy.
    [Get("/api/v2/history")]
    Task<HistoryResponse> GetHistoryAsync(string key, CancellationToken cancellationToken);

    [Get("/api/v2/prices/class_instance/{currency}.json")]
    Task<Stream> GetClassInstancePricesAsync(string currency, CancellationToken cancellationToken);

    [Get("/api/v2/dictionary/names.json")]
    Task<string> GetNamesAsync(CancellationToken cancellationToken);

    [Get("/api/v2/get-list-items-info")]
    Task<string> GetListItemsInfoAsync(string key, [AliasAs("list_hash_name[]")] string listHashName, CancellationToken cancellationToken);

    [Get("/api/v2/my-inventory")]
    Task<InventoryResponse> GetInventoryAsync(string key, CancellationToken cancellationToken);

    [Get("/api/v2/update-inventory")]
    Task<UpdateInventoryResponse> UpdateInventoryAsync(string key, string lang, CancellationToken cancellationToken);

    [Get("/api/v2/items")]
    Task<ItemsResponse> GetItemsAsync(string key, CancellationToken cancellationToken);

    [Post("/api/v2/mass-add-to-sale")]
    Task<MassSaleResponse> MassAddToSaleAsync(string key, string cur, [Body(BodySerializationMethod.Serialized)] MassAddBody body, CancellationToken cancellationToken);

    [Post("/api/v2/mass-set-price-mhn")]
    Task<MassSaleResponse> MassSetPriceMhnAsync(string key, string cur, [Body(BodySerializationMethod.Serialized)] MassSetPriceMhnBody body, CancellationToken cancellationToken);

    [Get("/api/v2/remove-all-from-sale")]
    Task<RemoveAllResponse> RemoveAllFromSaleAsync(string key, CancellationToken cancellationToken);

    [Get("/api/v2/bid-ask")]
    Task<BidAskResponse> BidAskAsync(string key, [AliasAs("hash_name")] string hashName, string? phase, CancellationToken cancellationToken);

    [Get("/api/v2/trades")]
    Task<TradesResponse> TradesAsync(string key, int extended, CancellationToken cancellationToken);

    // The p2p delivery template for every item the market is waiting on. Returns the ingredients of a Steam offer, not an
    // offer id, because in p2p the counterparty is a person and nobody has created one - see the sending design.
    [Get("/api/v2/trade-request-give-p2p-all")]
    Task<GiveP2PAllResponse> GiveP2pAllAsync(string key, CancellationToken cancellationToken);

    [Get("/api/v2/trade-ready")]
    Task<TradeReadyResponse> TradeReadyAsync(string key, [AliasAs("tradeoffer")] string tradeOffer, CancellationToken cancellationToken);
}

internal sealed class TradesResponse
{
    public bool Success { get; set; }

    public string? Error { get; set; }

    public List<TradeEntry>? Trades { get; set; }
}

internal sealed class GiveP2PAllResponse
{
    public bool Success { get; set; }

    public string? Error { get; set; }

    public List<GiveP2POffer>? Offers { get; set; }
}

internal sealed class GiveP2POffer
{
    // The buyer's account id. The market reports the 32-bit form, so it is widened at the seam, never used raw.
    public ulong Partner { get; set; }

    public string? Token { get; set; }

    [JsonPropertyName("tradeoffermessage")]
    public string? TradeOfferMessage { get; set; }

    public List<GiveP2PItem>? Items { get; set; }
}

internal sealed class GiveP2PItem
{
    [JsonPropertyName("appid")]
    public int AppId { get; set; }

    [JsonPropertyName("contextid")]
    public int ContextId { get; set; }

    [JsonPropertyName("assetid")]
    public string? AssetId { get; set; }

    public int Amount { get; set; }
}

internal sealed class TradeReadyResponse
{
    public bool Success { get; set; }

    public string? Error { get; set; }
}

internal sealed class TradeEntry
{
    public string? Dir { get; set; }

    [JsonPropertyName("trade_id")]
    public string? TradeId { get; set; }

    [JsonPropertyName("bot_id")]
    public string? BotId { get; set; }

    // Only with extended=1: the market items the trade carries, keyed by item_id. How a buy-order fill, which has no custom
    // id, finds the offer that delivers it.
    [JsonPropertyName("list_item_id")]
    public Dictionary<string, JsonElement>? Items { get; set; }
}

internal sealed class InventoryResponse
{
    public bool Success { get; set; }

    public List<InventoryEntry>? Items { get; set; }
}

internal sealed class InventoryEntry
{
    public string? Id { get; set; }

    [JsonPropertyName("market_hash_name")]
    public string? MarketHashName { get; set; }

    public int Tradable { get; set; }
}

internal sealed class ItemsResponse
{
    public bool Success { get; set; }

    public List<SaleItemEntry>? Items { get; set; }
}

internal sealed class UpdateInventoryResponse
{
    public bool Success { get; set; }
}

internal sealed class SaleItemEntry
{
    [JsonPropertyName("item_id")]
    public long ItemId { get; set; }

    [JsonPropertyName("market_hash_name")]
    public string? MarketHashName { get; set; }

    public decimal Price { get; set; }

    public string? Status { get; set; }

    public int Position { get; set; }
}

internal sealed class MassAddBody
{
    [JsonPropertyName("items")]
    public required List<MassAddItem> Items { get; set; }
}

internal sealed class MassAddItem
{
    [JsonPropertyName("asset")]
    public long Asset { get; set; }

    [JsonPropertyName("price")]
    public int Price { get; set; }
}

internal sealed class MassSaleResponse
{
    public bool Success { get; set; }

    public string? Error { get; set; }

    public List<MassSaleItemResult>? Items { get; set; }
}

internal sealed class MassSaleItemResult
{
    public bool Success { get; set; }

    public long Asset { get; set; }

    [JsonPropertyName("item_id")]
    public long? ItemId { get; set; }

    public string? Error { get; set; }
}

internal sealed class MassSetPriceMhnBody
{
    [JsonPropertyName("market_hash_name")]
    public required string MarketHashName { get; set; }

    [JsonPropertyName("price")]
    public int Price { get; set; }
}

internal sealed class RemoveAllResponse
{
    public bool Success { get; set; }

    public int Count { get; set; }
}

internal sealed class BidAskResponse
{
    public List<PriceLevel>? Bid { get; set; }

    public List<PriceLevel>? Ask { get; set; }
}

internal sealed class PriceLevel
{
    public decimal Price { get; set; }

    public int Total { get; set; }
}

internal sealed class SetOrderResponse
{
    public bool Success { get; set; }

    public string? Error { get; set; }
}

internal sealed class OrdersResponse
{
    public bool Success { get; set; }

    public List<OrderItem>? Orders { get; set; }
}

internal sealed class DeleteOrdersResponse
{
    public bool Success { get; set; }

    [JsonPropertyName("deleted_orders")]
    public int DeletedOrders { get; set; }
}

internal sealed class TestResponse
{
    public bool Success { get; set; }

    public TestStatus? Status { get; set; }
}

internal sealed class PingResponse
{
    public bool Success { get; set; }

    public string? Ping { get; set; }

    public bool Online { get; set; }

    public bool P2p { get; set; }

    public bool SteamApiKey { get; set; }

    public string? Message { get; set; }
}

internal sealed class PingNewBody
{
    [JsonPropertyName("access_token")]
    public required string AccessToken { get; set; }
}

internal sealed class GoOfflineResponse
{
    public bool Success { get; set; }
}

internal sealed class TestStatus
{
    [JsonPropertyName("user_token")]
    public bool UserToken { get; set; }

    [JsonPropertyName("trade_check")]
    public bool TradeCheck { get; set; }

    [JsonPropertyName("site_online")]
    public bool SiteOnline { get; set; }

    [JsonPropertyName("site_notmpban")]
    public bool SiteNoTempBan { get; set; }

    [JsonPropertyName("steam_web_api_key")]
    public bool SteamWebApiKey { get; set; }
}

internal sealed class OrderItem
{
    [JsonPropertyName("hash_name")]
    public string? HashName { get; set; }

    public int Price { get; set; }
}

internal sealed class OrdersLogResponse
{
    public bool Success { get; set; }

    public List<OrderLogItem>? Orders { get; set; }
}

internal sealed class OrderLogItem
{
    [JsonPropertyName("hash_name")]
    public string? HashName { get; set; }

    [JsonPropertyName("item_id")]
    public long ItemId { get; set; }

    public int Price { get; set; }

    public string? Executed { get; set; }
}

// Shape measured live 2026-10-04: ids and stage are strings.
internal sealed class HistoryResponse
{
    public bool Success { get; set; }

    public List<HistoryEntry>? Data { get; set; }
}

internal sealed class HistoryEntry
{
    [JsonPropertyName("item_id")]
    public string? ItemId { get; set; }

    public string? Event { get; set; }

    public string? Stage { get; set; }

    public string? Paid { get; set; }

    [JsonPropertyName("custom_id")]
    public string? CustomId { get; set; }

    [JsonPropertyName("assetid")]
    public string? AssetId { get; set; }
}

internal sealed class GetMoneyResponse
{
    public bool Success { get; set; }

    public decimal Money { get; set; }

    public string? Currency { get; set; }
}

internal sealed class GetMySteamIdResponse
{
    public bool Success { get; set; }

    [JsonPropertyName("steamid64")]
    public string? SteamId64 { get; set; }
}

internal sealed class GetWsTokenResponse
{
    public bool Success { get; set; }

    public string? Token { get; set; }
}

internal sealed class BuyResponse
{
    public bool Success { get; set; }

    public string? Id { get; set; }

    public string? Error { get; set; }
}

internal sealed class BuyInfoResponse
{
    public bool Success { get; set; }

    public BuyInfoData? Data { get; set; }
}

internal sealed class BuyInfoData
{
    public string? Stage { get; set; }

    public decimal? Paid { get; set; }

    [JsonPropertyName("market_hash_name")]
    public string? MarketHashName { get; set; }

    [JsonPropertyName("trade_id")]
    public string? TradeId { get; set; }

    [JsonPropertyName("assetid")]
    public string? AssetId { get; set; }
}

internal sealed class SearchResponse
{
    public bool Success { get; set; }

    public List<SearchItem>? Data { get; set; }
}

// data is an object keyed by hash name, or [] when nobody is selling - hence an element rather than a dictionary.
internal sealed class OffersResponse
{
    public bool Success { get; set; }

    public JsonElement Data { get; set; }

    public IEnumerable<OfferItem> Offers() =>
        Data.ValueKind == JsonValueKind.Object
            ? Data.EnumerateObject().SelectMany(p => p.Value.Deserialize<List<OfferItem>>(TmJson.Options) ?? [])
            : [];
}

internal sealed class OfferItem
{
    public int Price { get; set; }
}

internal sealed class SearchItem
{
    public string? Id { get; set; }

    public int Price { get; set; }

    // Copies on offer at this price from this one seller-and-variant group. Absent on older replies, where the entry is
    // a single copy.
    public int Count { get; set; } = 1;
}