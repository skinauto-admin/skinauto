using System.Text.Json.Serialization;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// The new market's account reads (QueryMyListings, QueryMyBuyOrders, QueryMyHistory), which replaced /market/mylistings/
// and /market/myhistory/ when Steam retired both on 2026-12-03 - they answer 404 for everyone since. Shapes follow the
// community clients that ported first (aiosteampy, steampy, skin-hq); numbers arrive as strings on some fields and as
// numbers on others, so every count and amount reads either.
internal sealed class UserQueryEnvelope<T>
{
    public UserQueryPage<T>? Data { get; set; }
}

internal sealed class UserQueryPage<T>
{
    // 1 is success; anything else is Steam refusing the query.
    [JsonPropertyName("eResult")]
    public int Result { get; set; }

    [JsonPropertyName("rgItems")]
    public List<T>? Items { get; set; }

    [JsonPropertyName("cTotal")]
    public int Total { get; set; }
}

internal sealed class MyListingEntry
{
    public MyListing? Listing { get; set; }

    // The only place the item's name is stated: the listing's asset carries ids alone.
    public HistoryAsset? Description { get; set; }
}

internal sealed class MyListing
{
    [JsonPropertyName("listingid")]
    public string? ListingId { get; set; }

    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public long Price { get; set; }

    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public long Fee { get; set; }

    public int Status { get; set; }

    public OwnListingAsset? Asset { get; set; }
}

internal sealed class MyBuyOrderEntry
{
    public MyBuyOrder? Order { get; set; }
}

internal sealed class MyBuyOrder
{
    [JsonPropertyName("buy_orderid")]
    public string? BuyOrderId { get; set; }

    [JsonPropertyName("appid")]
    public int AppId { get; set; }

    [JsonPropertyName("hash_name")]
    public string? HashName { get; set; }

    [JsonPropertyName("wallet_currency")]
    public int WalletCurrency { get; set; }

    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public long Price { get; set; }

    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public int Quantity { get; set; }

    [JsonPropertyName("quantity_remaining")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public int QuantityRemaining { get; set; }
}

internal sealed class MyHistoryEntry
{
    public const int Sold = 3;

    public const int Purchased = 4;

    [JsonPropertyName("event_type")]
    public int EventType { get; set; }

    // Milliseconds, unlike every other Steam timestamp.
    [JsonPropertyName("time_event")]
    public long TimeEvent { get; set; }

    public MyHistoryListing? Listing { get; set; }

    public HistoryAsset? Description { get; set; }

    public MyHistoryPurchase? Purchase { get; set; }
}

internal sealed class MyHistoryListing
{
    public HistoryPurchaseAsset? Asset { get; set; }
}

internal sealed class MyHistoryPurchase
{
    // A purchase states what we paid; a sale states only what we received, with no fee split.
    [JsonPropertyName("paid_amount")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public long PaidAmount { get; set; }

    [JsonPropertyName("paid_fee")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public long PaidFee { get; set; }

    [JsonPropertyName("received_amount")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public long ReceivedAmount { get; set; }
}