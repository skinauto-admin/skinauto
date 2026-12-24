using SkinAuto.Client.Domain.Operators;
using System.Collections.Concurrent;

namespace SkinAuto.Client.Application.Bot.Books;

// Tracks the last order we placed live, per venue item, so the coordinator can detect quantity edits
// (the market's get-orders returns price only, no count). RAM-only; cleared on stop/shutdown.
public sealed class LiveOrderBook
{
    private readonly ConcurrentDictionary<ItemKey, (decimal Price, int Count)> _orders = new();

    public (decimal Price, int Count)? Get(ItemKey key) =>
        _orders.TryGetValue(key, out var value) ? value : null;

    public void Set(ItemKey key, decimal price, int count) => _orders[key] = (price, count);

    public void Remove(ItemKey key) => _orders.TryRemove(key, out _);

    public void Decrement(ItemKey key)
    {
        if (_orders.TryGetValue(key, out var value) && value.Count > 0)
        {
            _orders[key] = (value.Price, value.Count - 1);
        }
    }

    public IReadOnlyCollection<ItemKey> Entries() => [.. _orders.Keys];

    public void Clear() => _orders.Clear();
}