using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Bot.Coordinators;

// The shortest gap allowed between two reprices of the same listing, because a venue's ask ladder trails its own writes.
// Inside that gap the book still reports our previous price, and a price below ours that the book does not attribute to
// us reads as a rival - so the bot undercut its own former listing and walked the ask down against nothing. Observed on
// market.csgo.com: repriced 0.026 -> 0.028 at 14:49:26, book still listing 0.026 at 14:49:40 (undercut to 0.025 on the
// strength of it), book finally current at 14:49:56. TM also rate-limits the write itself and refused that second one
// with `too_often`, so the same window keeps the bot inside the limit as well as away from the ghost.
//
// Attempts are recorded, not successes: a refused reprice is exactly the case TM is asking us to back off from, and the
// refusal is already visible in the log and retried once this window passes.
public sealed class RepriceCooldown(TimeProvider time)
{
    // Comfortably past the 30s catch-up measured above rather than level with it, since the lag is a property of the
    // venue's cache and not a number it promises.
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(45);

    private readonly Dictionary<ItemKey, DateTimeOffset> _lastAttempt = [];

    // True when the caller may reprice now, recording the attempt so the next cycle inside the window is turned away.
    // Checked and recorded together because the answer is only meaningful to a caller that is about to act on it.
    public bool ShouldReprice(ItemKey item)
    {
        lock (_lastAttempt)
        {
            var now = time.GetUtcNow();
            if (_lastAttempt.TryGetValue(item, out var last) && now - last < Window)
            {
                return false;
            }

            _lastAttempt[item] = now;
            return true;
        }
    }

    public void Clear()
    {
        lock (_lastAttempt)
        {
            _lastAttempt.Clear();
        }
    }
}