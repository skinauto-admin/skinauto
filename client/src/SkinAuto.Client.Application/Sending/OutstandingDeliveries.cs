using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Activity;

namespace SkinAuto.Client.Application.Sending;

// Which sold assets already have a live Steam offer against them, whether that offer is confirmed, and which ones the last
// send was refused for. The venue keeps handing out the same delivery template until the item actually moves, so without
// this the delivery poll sends a fresh offer every cycle: five live offers to one buyer for one item was the result.
//
// Stored, not cached: an in-memory map is empty after a restart, a profile switch or a sign-out while the venue is still
// handing out the same template, which put the duplicate straight back. The rows are profile-owned, so isolation between
// profiles comes from the database rather than from one instance each.
//
// Keyed per asset, and every asset in an offer is recorded, because the venue may group two of a buyer's purchases into one
// template - tracking only the first would leave the second re-sendable under a differently grouped template.
public sealed class OutstandingDeliveries(IDeliveryAttemptStore store)
{
    // The buyer's own patience, and what the venue's countdown allows for. Past this the offer is cancelled and the template
    // re-requested, so the buyer's trade token is refreshed rather than retried until it expires.
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(10);

    // A send Steam refused is usually refused for a standing reason - a private inventory, a dead trade token - so retrying
    // it every cycle only repeats the notification. Long enough to stop the spam, short enough to recover inside `left`.
    public static readonly TimeSpan FailureBackoff = TimeSpan.FromMinutes(5);

    // Far longer than any sale stays open, because a row outliving its sale costs nothing and a row retired early mints a
    // duplicate offer. Bounded only so the table does not gain a permanent row per item ever sold.
    private static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    public async Task RememberAsync(
        IReadOnlyList<long> assets, TradeOfferId offer, DateTimeOffset sentAt, CancellationToken cancellationToken = default)
    {
        await store.UpsertAsync(
            [.. assets.Select(a => new DeliveryAttempt { AssetId = a, TradeOfferId = offer.Value, SentAt = sentAt })],
            cancellationToken);
        await store.PruneAsync(sentAt - Retention, cancellationToken);
    }

    // Kept, not forgotten, once confirmed: the venue still lists the item until the buyer accepts, so forgetting it here
    // would put us straight back to minting a second offer on the next cycle.
    public async Task MarkConfirmedAsync(IReadOnlyList<long> assets, CancellationToken cancellationToken = default)
    {
        // Only what is already on record: an asset with no row has no offer to call confirmed, and inserting one here
        // would invent a delivery that never happened.
        var rows = await store.FindAsync(assets, cancellationToken);
        foreach (var row in rows)
        {
            row.Confirmed = true;
        }

        await store.UpsertAsync(rows, cancellationToken);
    }

    public Task ForgetAsync(IReadOnlyList<long> assets, CancellationToken cancellationToken = default) =>
        store.DeleteAsync(assets, cancellationToken);

    // Any asset already covered by a live offer blocks the whole draft: re-sending would double up on that asset even if
    // the rest of the draft is new.
    public async Task<Delivery?> FindAsync(IReadOnlyList<long> assets, CancellationToken cancellationToken = default)
    {
        var rows = await store.FindAsync(assets, cancellationToken);
        return rows.FirstOrDefault(r => r.TradeOfferId is { Length: > 0 } && r.SentAt is not null) is { } row
            ? new Delivery(new TradeOfferId(row.TradeOfferId!), row.SentAt!.Value, row.Confirmed)
            : null;
    }

    public Task RememberRefusalAsync(
        IReadOnlyList<long> assets, DateTimeOffset at, CancellationToken cancellationToken = default) =>
        store.UpsertAsync([.. assets.Select(a => new DeliveryAttempt { AssetId = a, RefusedAt = at })], cancellationToken);

    public async Task<bool> RefusedRecentlyAsync(
        IReadOnlyList<long> assets, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        (await store.FindAsync(assets, cancellationToken)).Any(r => r.RefusedAt is { } at && now - at < FailureBackoff);

    public sealed record Delivery(TradeOfferId Offer, DateTimeOffset SentAt, bool Confirmed)
    {
        public bool IsStale(DateTimeOffset now) => now - SentAt >= RetryAfter;
    }
}