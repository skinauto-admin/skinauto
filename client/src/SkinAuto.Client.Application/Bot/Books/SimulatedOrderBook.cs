using SkinAuto.Client.Domain.Operators;
using System.Collections.Concurrent;

namespace SkinAuto.Client.Application.Bot.Books;

public sealed class SimulatedOrderBook
{
    private readonly ConcurrentDictionary<ItemKey, decimal> _orders = new();

    public IReadOnlyDictionary<ItemKey, decimal> Snapshot(OperatorId @operator) =>
        _orders.Where(entry => entry.Key.Operator == @operator)
            .ToDictionary(entry => entry.Key, entry => entry.Value);

    public void Set(ItemKey key, decimal price) => _orders[key] = price;

    public void Remove(ItemKey key) => _orders.TryRemove(key, out _);

    public void Clear() => _orders.Clear();
}