using SkinAuto.Client.Domain.Operators;
using System.Collections.Concurrent;

namespace SkinAuto.Client.Application.Bot.Books;

// Item ids this profile has watched on sale. A venue that gives a finished sale no date (market.com past handover) can
// only be told from a sale made before the rule - or before this install - by having seen it listed. Kept across a
// selling stop on purpose: a copy sold just before the stop is delivered while selling is off and has to be claimed after.
public sealed class SeenListings
{
    private readonly ConcurrentDictionary<(OperatorId, long), byte> _seen = new();

    public void Add(OperatorId id, long itemId) => _seen.TryAdd((id, itemId), 0);

    public bool Contains(OperatorId id, long itemId) => _seen.ContainsKey((id, itemId));
}