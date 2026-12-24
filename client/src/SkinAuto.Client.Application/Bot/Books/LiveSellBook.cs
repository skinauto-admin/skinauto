using SkinAuto.Client.Domain.Operators;
using System.Collections.Concurrent;

namespace SkinAuto.Client.Application.Bot.Books;

public sealed class LiveSellBook
{
    private readonly ConcurrentDictionary<ItemKey, (decimal Price, int Count)> _listings = new();

    public (decimal Price, int Count)? Get(ItemKey key) =>
        _listings.TryGetValue(key, out var value) ? value : null;

    public void Set(ItemKey key, decimal price, int count) => _listings[key] = (price, count);

    public void Remove(ItemKey key) => _listings.TryRemove(key, out _);

    public void Decrement(ItemKey key)
    {
        if (_listings.TryGetValue(key, out var value) && value.Count > 0)
        {
            _listings[key] = (value.Price, value.Count - 1);
        }
    }

    public IReadOnlyCollection<ItemKey> Entries() => [.. _listings.Keys];

    public void Clear() => _listings.Clear();
}