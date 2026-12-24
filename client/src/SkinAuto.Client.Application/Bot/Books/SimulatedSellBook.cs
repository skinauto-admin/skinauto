using SkinAuto.Client.Domain.Operators;
using System.Collections.Concurrent;

namespace SkinAuto.Client.Application.Bot.Books;

public sealed class SimulatedSellBook
{
    private readonly ConcurrentDictionary<ItemKey, decimal> _listings = new();

    public IReadOnlyDictionary<ItemKey, decimal> Snapshot(OperatorId @operator) =>
        _listings.Where(entry => entry.Key.Operator == @operator)
            .ToDictionary(entry => entry.Key, entry => entry.Value);

    public void Set(ItemKey key, decimal price) => _listings[key] = price;

    public void Remove(ItemKey key) => _listings.TryRemove(key, out _);

    public void Clear() => _listings.Clear();
}