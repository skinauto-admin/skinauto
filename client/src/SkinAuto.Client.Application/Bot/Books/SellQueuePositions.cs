using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using System.Collections.Concurrent;

namespace SkinAuto.Client.Application.Bot.Books;

public sealed class SellQueuePositions
{
    private readonly ConcurrentDictionary<ItemKey, QueueRange> _positions = new();

    public QueueRange? Get(ItemKey key) =>
        _positions.TryGetValue(key, out var range) ? range : null;

    public void Set(ItemKey key, QueueRange range) => _positions[key] = range;

    public void Remove(ItemKey key) => _positions.TryRemove(key, out _);

    public void Clear() => _positions.Clear();
}