using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Selling.Queries;

// Keeps a venue's cache-refresh (market.com's update-inventory) from firing on every open of the sell dialog. The dialog
// asks for a refresh whenever it is opened or the venue tab is switched; without a throttle a user adding several items
// in a row would pay the paged, rate-limited re-read each time. Per profile so two profiles cannot suppress each other's
// refresh; the same instance is shared across a profile's request scopes, which is why it is not scoped to the handler.
public sealed class InventoryRefreshThrottle(TimeProvider time)
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);

    private readonly Dictionary<OperatorId, DateTimeOffset> _lastRefreshed = [];

    // True when the caller may refresh now, recording the attempt so the next caller inside the window is turned away.
    // Checking and recording together, under the lock, so two concurrent opens do not both decide to refresh. A forced
    // refresh - the user pressing the button - always goes through and resets the window, since they are asking for fresh
    // data on purpose and should not be told to wait out a cache they cannot see.
    public bool ShouldRefresh(OperatorId @operator, bool force = false)
    {
        lock (_lastRefreshed)
        {
            var now = time.GetUtcNow();
            if (!force && _lastRefreshed.TryGetValue(@operator, out var last) && now - last < Interval)
            {
                return false;
            }

            _lastRefreshed[@operator] = now;
            return true;
        }
    }

    public void Clear()
    {
        lock (_lastRefreshed)
        {
            _lastRefreshed.Clear();
        }
    }
}