using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Operators;
using System.Collections.Concurrent;

namespace SkinAuto.Client.Application.Bot.Coordinators;

public sealed class InventorySync(IServiceScopeFactory scopeFactory)
{
    // How often the venue is asked to re-read its mirror from Steam (market.com's update-inventory). This is the paced,
    // rate-limited call. The read that follows it is cheap and runs every time, so a re-read that has not settled yet -
    // market.com takes 10-20s - is picked up on the next pass instead of being frozen out until this interval elapses.
    private static readonly TimeSpan ReSyncInterval = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<OperatorId, Entry> _entries = new();

    private sealed class Entry
    {
        public IReadOnlyList<InventoryItem> Items = [];
        public DateTimeOffset LastReSync = DateTimeOffset.MinValue;
        public bool Read;
    }

    public void Clear() => _entries.Clear();

    public IReadOnlyList<InventoryItem> Cached(OperatorId @operator) =>
        _entries.TryGetValue(@operator, out var entry) ? entry.Items : [];

    // Synced once the mirror has actually been read, not merely once a re-read was requested: the read is what fills the
    // cache the sell pass lists from, and a request whose result has not been read back yet has synced nothing.
    public bool HasSynced(OperatorId @operator) =>
        _entries.TryGetValue(@operator, out var entry) && entry.Read;

    public async Task RefreshAsync(OperatorId @operator, IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default)
    {
        var entry = _entries.GetOrAdd(@operator, static _ => new Entry());

        using var scope = scopeFactory.CreateScope();
        if (scope.ServiceProvider.GetRequiredService<IOperatorRegistry>().Get(@operator) is not IOperatorInventory inventory)
        {
            return;
        }

        // Only the re-read is throttled; the read below runs every pass so a freshly deposited item appears within a
        // pass or two of market.com settling rather than after the full re-read interval.
        if (DateTimeOffset.UtcNow - entry.LastReSync >= ReSyncInterval)
        {
            await inventory.RefreshInventoryAsync(inPlay, cancellationToken);
            entry.LastReSync = DateTimeOffset.UtcNow;
        }

        entry.Items = await inventory.GetInventoryAsync(inPlay, cancellationToken);
        entry.Read = true;
    }
}