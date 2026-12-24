using System.Text.Json.Serialization;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// The snipe path's three reads and one write, verified live on 2026-09-13 by buying one copy at the market floor.
internal sealed class DescriptionEnvelope
{
    public ItemDescription? Data { get; set; }
}

// QueryDescription, positional args [appid, market_hash_name]. One request, and everything on it is immutable.
internal sealed class ItemDescription
{
    [JsonPropertyName("market_hash_name")]
    public string? MarketHashName { get; set; }

    [JsonPropertyName("market_bucket_group_id")]
    public string? BucketGroupId { get; set; }

    // Measured 2026-09-19: non-empty for an item the account has never owned, which is the only place a buy preview can
    // get a picture from - the inventory-fed icon cache has nothing for an item that was never held. icon_url_large comes
    // back empty, so it is not worth a field.
    [JsonPropertyName("icon_url")]
    public string? IconUrl { get; set; }

    public bool Commodity { get; set; }

    public List<ItemTag>? Tags { get; set; }
}

internal sealed class ItemTag
{
    public string? Category { get; set; }

    [JsonPropertyName("internal_name")]
    public string? InternalName { get; set; }
}

internal sealed class ListingsEnvelope
{
    public ListingsPage? Data { get; set; }
}

// QueryPriceHistory, positional args [appid, market_hash_name]. Measured 2026-09-19: hourly medians for recent days and
// daily further back, and they are the GROSS a buyer paid - the same side of the fee the domain prices in.
internal sealed class PriceHistoryEnvelope
{
    public PriceHistoryPage? Data { get; set; }
}

internal sealed class PriceHistoryPage
{
    [JsonPropertyName("ecurrency")]
    public int Currency { get; set; }

    public List<PriceHistoryPoint>? Prices { get; set; }
}

internal sealed class PriceHistoryPoint
{
    public long Time { get; set; }

    // A float in MAJOR units of the wallet currency - the one price on this venue that is not minor. Checked against a live
    // ask for the same item, not assumed.
    [JsonPropertyName("price_median")]
    public decimal PriceMedian { get; set; }

    public int Purchases { get; set; }
}

internal sealed class ListingsPage
{
    // 1 is OK. Absent on older replies. Measured 2026-12-24: a throttled query answers 10 (busy) with no rows, which must not
    // read as "nobody is selling".
    [JsonPropertyName("eResult")]
    public int? Result { get; set; }

    [JsonPropertyName("total_count")]
    public int TotalCount { get; set; }

    public bool More { get; set; }

    public List<ListingRow>? Listings { get; set; }
}

// Cheapest first. unPricePerUnit is the seller's net and unFeePerUnit the buyer's fee; together they are the gross the
// order book quotes, which is how the two reads agree.
internal sealed class ListingRow
{
    [JsonPropertyName("listingid")]
    public string? ListingId { get; set; }

    [JsonPropertyName("unPricePerUnit")]
    public long NetPerUnit { get; set; }

    [JsonPropertyName("unFeePerUnit")]
    public long FeePerUnit { get; set; }

    [JsonPropertyName("eCurrency")]
    public int Currency { get; set; }

    [JsonPropertyName("bMine")]
    public bool Mine { get; set; }

    public ItemDescription? Description { get; set; }
}

// buylisting answers 200 for a completed purchase and puts its success flag inside the wallet it returns, not at the top
// level - so HTTP status is what decides, exactly as Steam's own client does it.
internal sealed class BuyListingResponse
{
    [JsonPropertyName("wallet_info")]
    public BuyListingWallet? WalletInfo { get; set; }

    [JsonPropertyName("need_confirmation")]
    public bool NeedConfirmation { get; set; }

    public BuyOrderConfirmationRef? Confirmation { get; set; }

    public string? Message { get; set; }
}

internal sealed class BuyListingWallet
{
    public int Success { get; set; }

    [JsonPropertyName("wallet_balance")]
    public string? Balance { get; set; }
}