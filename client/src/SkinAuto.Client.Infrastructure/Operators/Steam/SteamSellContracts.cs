using System.Text.Json;
using System.Text.Json.Serialization;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// ⚠ UNVERIFIED against a live listing. Every other Steam shape in this adapter was measured against a real exchange.
// These three were read out of economy_v2.js and the legacy endpoint's documented behaviour, because the account that
// would settle them holds nothing it is allowed to list - every copy on it was bought on the market and is under the
// 7-day marketable restriction. The Steam Market probes keep the verification as its own step for exactly this reason.
//
// The lesson from S3a applies with full force here: a fixture written from a misreading agrees with the misreading and
// passes. So the code below prefers shapes that cannot be silently wrong - searching for an asset id across contexts
// rather than assuming one, treating a missing field as unknown rather than as zero - and the tests say which
// assumption they encode.
internal sealed class SellItemResponse
{
    // Bool here, int on createbuyorder. Steam is not consistent about this even between two writes on the same host, and
    // guessing wrong would read every successful listing as a failure - so both are accepted.
    [JsonPropertyName("success")]
    public JsonElement Success { get; set; }

    public bool Listed =>
        Success.ValueKind == JsonValueKind.True
        || (Success.ValueKind == JsonValueKind.Number && Success.TryGetInt32(out var flag) && flag == 1);

    // No listing id comes back, which is the whole reason the confirmation has to be matched through mylistings.
    [JsonPropertyName("requires_confirmation")]
    public int RequiresConfirmation { get; set; }

    [JsonPropertyName("needs_mobile_confirmation")]
    public bool NeedsMobileConfirmation { get; set; }

    // A hard stop rather than an error case: an account on email confirmation cannot be automated at all.
    [JsonPropertyName("needs_email_confirmation")]
    public bool NeedsEmailConfirmation { get; set; }

    [JsonPropertyName("email_domain")]
    public string? EmailDomain { get; set; }

    public string? Message { get; set; }
}

// One of our own listings, active or awaiting confirmation. price and fee are the seller's payout and the buyer's fee in
// minor units, so their sum is the gross the domain prices in - the same split every other Steam surface uses.
internal sealed class OwnListingRow
{
    [JsonPropertyName("listingid")]
    public string? ListingId { get; set; }

    [JsonPropertyName("price")]
    public long Price { get; set; }

    [JsonPropertyName("fee")]
    public long Fee { get; set; }

    public long Gross => Price + Fee;

    // Steam's own listing status code. Not interpreted: this adapter reports a listing it can see as listed, and a sale
    // is detected from history instead, because a sold listing leaves this array entirely.
    public int Status { get; set; }

    public OwnListingAsset? Asset { get; set; }
}

internal sealed class OwnListingAsset
{
    [JsonPropertyName("appid")]
    public int AppId { get; set; }

    [JsonPropertyName("contextid")]
    public string? ContextId { get; set; }

    // The asset id the listing was created from, which is what a relist has to point at again.
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    // Occasionally inlined on the asset rather than only in the descriptions map. Preferred when present, since it needs
    // no lookup at all.
    [JsonPropertyName("market_hash_name")]
    public string? MarketHashName { get; set; }
}