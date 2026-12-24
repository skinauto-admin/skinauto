namespace SkinAuto.Client.Application.Sending;

// Confirmation ids this app asked Steam for and is confirming itself, so the poller leaves them alone for the second or
// two in between. Ours by construction: Steam handed each one back in the response to our own write, which is a stronger
// claim than any after-the-fact match - nothing here is guessed from a headline or a price.
//
// Without this the confirmation poller, which runs every five seconds, can catch a buy order's confirmation mid-flight
// and file it as "needs review" - telling the user to approve only what they recognise, about an order the bot placed a
// moment ago and is already handling.
public sealed class SelfHandledConfirmations
{
    // Long enough to cover a confirm-and-retry over a slow link, short enough that a crash between claim and release
    // cannot hide a real confirmation from review for long.
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(2);

    private readonly Lock _gate = new();

    private readonly Dictionary<string, DateTimeOffset> _claimed = [];

    private int _writing;

    private DateTimeOffset _lastWriteEnded = DateTimeOffset.MinValue;

    // Spans a request that can make Steam create a confirmation, from before it is sent until the adapter has claimed and
    // answered what it created. Steam creates the confirmation before the adapter can know its id, so a claim alone always
    // leaves a gap; this closes it without a timer.
    public IDisposable Writing()
    {
        lock (_gate)
        {
            _writing++;
        }

        return new WriteScope(this);
    }

    // Whether a confirmation listed at listedAt can no longer be the bot's own: nothing is mid-write now, and nothing
    // finished since the list was fetched. A write that ended after the fetch may have created, claimed, confirmed and
    // released one of the listed confirmations before the caller looked - that list cannot tell, the next one can.
    public bool IsQuietSince(DateTimeOffset listedAt)
    {
        lock (_gate)
        {
            return _writing == 0 && _lastWriteEnded < listedAt;
        }
    }

    public void Claim(string confirmationId)
    {
        lock (_gate)
        {
            _claimed[confirmationId] = DateTimeOffset.UtcNow;
        }
    }

    public void Release(string confirmationId)
    {
        lock (_gate)
        {
            _claimed.Remove(confirmationId);
        }
    }

    public bool IsClaimed(string confirmationId)
    {
        lock (_gate)
        {
            Sweep();
            return _claimed.ContainsKey(confirmationId);
        }
    }

    private void EndWrite()
    {
        lock (_gate)
        {
            _writing--;
            _lastWriteEnded = DateTimeOffset.UtcNow;
        }
    }

    private void Sweep()
    {
        var cutoff = DateTimeOffset.UtcNow - Ttl;
        foreach (var stale in _claimed.Where(c => c.Value < cutoff).Select(c => c.Key).ToList())
        {
            _claimed.Remove(stale);
        }
    }

    private sealed class WriteScope(SelfHandledConfirmations owner) : IDisposable
    {
        public void Dispose() => owner.EndWrite();
    }
}