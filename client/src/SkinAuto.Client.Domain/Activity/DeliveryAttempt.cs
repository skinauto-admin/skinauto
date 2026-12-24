namespace SkinAuto.Client.Domain.Activity;

// One row per sold asset the delivery pass has acted on: the live offer that covers it, or the moment Steam last refused
// to send one. Exactly one of the two sides is ever set, which is what lets an old row be retired on age alone.
//
// A row, not a dictionary entry, because the venue keeps handing out the same handover template until the buyer accepts.
// In memory this map is empty after a restart, a profile switch or a sign-out while that template is still live, and the
// next delivery pass mints a second Steam offer for a copy already on its way.
public sealed class DeliveryAttempt
{
    public required long AssetId { get; set; }

    // Null while the only thing recorded about this asset is a refusal - the point of that row is that no offer exists.
    public string? TradeOfferId { get; set; }

    public DateTimeOffset? SentAt { get; set; }

    public bool Confirmed { get; set; }

    public DateTimeOffset? RefusedAt { get; set; }
}