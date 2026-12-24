using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Domain.Activity;

// One row per Steam confirmation creator id (idempotency key) recording how the confirmation engine handled it —
// the activity log / audit for Sending. Mirrors PurchaseLog's role for buys/sells.
public sealed class TradeLog
{
    public required string TradeOfferId { get; set; }

    public ConfirmationKind? Kind { get; set; }

    public string? Headline { get; set; }

    // Steam's own one-line detail and icon: for a market confirmation they are the only thing identifying it.
    public string? Summary { get; set; }

    public string? Icon { get; set; }

    public string? Partner { get; set; }

    public string? Direction { get; set; }

    // Which venue's trade this confirmation belongs to; null until it is matched to one.
    public OperatorId? Operator { get; set; }

    public required string Status { get; set; }

    public string? Resolution { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    // Failed is left out on purpose: Steam still lists a confirmation whose approval failed, and it has to come back to
    // the review list for the user to try again.
    public bool IsSettledByUser => Resolution == TradeResolution.Manual && Status is TradeStatus.Confirmed or TradeStatus.Cancelled;
}

public static class TradeStatus
{
    public const string Expected = "expected";

    public const string OfferCreated = "offer_created";

    public const string AwaitingConfirm = "awaiting_confirm";

    public const string Confirmed = "confirmed";

    public const string Failed = "failed";

    public const string UnmatchedHeld = "unmatched_held";

    // Steam stopped listing the confirmation without this app answering it: approved or denied on a phone, cancelled on
    // Steam, or timed out - Steam does not say which, so the label must not claim any one of them.
    public const string Expired = "expired";

    public const string Cancelled = "cancelled";

    public static bool AwaitsSteam(string status) => status is UnmatchedHeld or AwaitingConfirm;
}

public static class TradeResolution
{
    public const string Auto = "auto";

    public const string Manual = "manual";
}

public enum ConfirmationKind
{
    Trade,
    Market,
    Other
}