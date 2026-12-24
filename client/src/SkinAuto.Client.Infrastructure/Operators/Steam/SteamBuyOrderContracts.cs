using System.Text.Json.Serialization;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// Verified against the live market on 2026-09-13 by placing one buy order at Steam's minimum price, reading it back and
// cancelling it. Every shape here came off that exchange rather than out of Steam's bundles, with one exception noted.
internal sealed class CreateBuyOrderResponse
{
    // 1 on success. 22 rides along with need_confirmation, so it is not a success flag on its own.
    public int Success { get; set; }

    [JsonPropertyName("buy_orderid")]
    public string? BuyOrderId { get; set; }

    [JsonPropertyName("need_confirmation")]
    public bool NeedConfirmation { get; set; }

    public BuyOrderConfirmationRef? Confirmation { get; set; }

    public string? Message { get; set; }
}

internal sealed class BuyOrderConfirmationRef
{
    // The mobile confirmation's own id, which is what the confirmation list is matched on.
    [JsonPropertyName("confirmation_id")]
    public string? ConfirmationId { get; set; }
}

internal sealed class CancelBuyOrderResponse
{
    public int Success { get; set; }

    public string? Error { get; set; }
}

// Measured row: {"appid":730,"hash_name":"Chroma 3 Case","wallet_currency":18,"price":"300","quantity":"1",
// "quantity_remaining":"1","buy_orderid":"8661806597","description":{…}}. Two things to note: hash_name is the plain
// market_hash_name we posted rather than the opaque bucket id Steam's own dialog sends, and the three numbers arrive as
// JSON *strings*.
internal sealed class BuyOrderRow
{
    [JsonPropertyName("appid")]
    public int AppId { get; set; }

    [JsonPropertyName("hash_name")]
    public string? HashName { get; set; }

    [JsonPropertyName("wallet_currency")]
    public int WalletCurrency { get; set; }

    // Per unit, not the total the order was placed for: Steam's own My Orders grid prints this in the price column
    // beside a separate quantity. Unverified for quantity > 1 - the one cycle we were authorised to run used one.
    [JsonPropertyName("price")]
    public string? Price { get; set; }

    [JsonPropertyName("quantity")]
    public string? Quantity { get; set; }

    [JsonPropertyName("quantity_remaining")]
    public string? QuantityRemaining { get; set; }

    [JsonPropertyName("buy_orderid")]
    public string? BuyOrderId { get; set; }
}

internal sealed class HistoryPurchaseAsset
{
    [JsonPropertyName("appid")]
    public int AppId { get; set; }

    [JsonPropertyName("contextid")]
    public string? ContextId { get; set; }

    [JsonPropertyName("id")]
    public string? Id { get; set; }

    // Where the copy landed in our own inventory. Absent while the transfer is still in flight.
    [JsonPropertyName("new_id")]
    public string? NewId { get; set; }

    // The inventory context, which is the one the descriptions are filed under - ContextId above is the market's own
    // holding context (16 on CS2) and finds nothing.
    [JsonPropertyName("new_contextid")]
    public string? NewContextId { get; set; }
}

internal sealed class HistoryAsset
{
    [JsonPropertyName("market_hash_name")]
    public string? MarketHashName { get; set; }
}