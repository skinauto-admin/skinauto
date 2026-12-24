using SkinAuto.Client.Domain.Operators;
using System.Collections.Concurrent;

namespace SkinAuto.Client.Application.Bot.Coordinators;

// What a quote was for. The same item is watched for different reasons off different sides of the book, so a sell sweep
// must not count as having refreshed the bid that bought it.
public enum RefreshPurpose
{
    Bid,
    Sell,
    Snipe,
}

// When each item was last quoted, so every venue is polled at its own interval instead of at the fastest venue's. The
// workers still tick at the shortest interval in play; this is what stops a 10-second venue dragging a 20-second one
// along with it.
//
// Keyed by item rather than by position in a rotation: an item added or removed mid-cycle starves nobody, and a key we
// have never seen is due immediately. Deliberately not persisted - a keyed map already survives the reshuffles a cursor
// index could not, and the only thing a column would add is skipping the first sweep after a restart, which is the one
// sweep actually worth making. It would cost a write per item per poll to buy that.
public sealed class ItemRefreshSchedule(TimeProvider time)
{
    private readonly ConcurrentDictionary<(RefreshPurpose, ItemKey), DateTimeOffset> _quotedAt = new();

    public bool IsDue(RefreshPurpose purpose, ItemKey item, TimeSpan interval) =>
        !_quotedAt.TryGetValue((purpose, item), out var last) || time.GetUtcNow() - last >= interval;

    public void MarkQuoted(RefreshPurpose purpose, ItemKey item) => _quotedAt[(purpose, item)] = time.GetUtcNow();

    // Oldest first, so a due set larger than the budget can serve still drains evenly instead of favouring whoever the
    // store happened to list first.
    public IReadOnlyList<T> Due<T>(RefreshPurpose purpose, IEnumerable<T> items, Func<T, ItemKey> key, TimeSpan interval) =>
        [.. items.Where(i => IsDue(purpose, key(i), interval)).OrderBy(i => QuotedAt(purpose, key(i)))];

    // An account switch leaves the previous account's timings behind, and they say nothing about the new one's items.
    public void Clear() => _quotedAt.Clear();

    private DateTimeOffset QuotedAt(RefreshPurpose purpose, ItemKey item) =>
        _quotedAt.TryGetValue((purpose, item), out var last) ? last : DateTimeOffset.MinValue;
}