using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Operators.Queries;

// The Operators page asks every venue for its account state and balance on each load, and a market that is slow to
// answer - or down behind its CDN - used to hold the whole page for 30 s a call. So the check runs in its own scope in
// the background, one at a time per venue, and a load waits for it only briefly: a quick market still shows the answer
// it just gave, a slow one shows the last answer (or nothing yet) while the check finishes behind it. The page's own
// polling picks up the result.
public sealed class OperatorStatusCache(IServiceScopeFactory scopes, TimeProvider time) : IProfileBound
{
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(2);

    private readonly Lock _gate = new();
    private readonly Dictionary<OperatorId, Task> _running = [];
    private readonly Dictionary<OperatorId, OperatorStatusSnapshot> _last = [];

    // Cancelled when the profile is forgotten (deleted, signed out), so a check never outlives the state it reports on.
    // Never disposed: a check can still start after Release and read the token, and a source with no timer holds nothing.
#pragma warning disable S2930
    private readonly CancellationTokenSource _stopped = new();
#pragma warning restore S2930

    /// The newest answer a check has given for this venue, or null when none has yet. A check publishes the account state
    /// as soon as it has it and the balance after, so a slow balance call does not hide a status that is already known.
    public async Task<OperatorStatusSnapshot?> GetAsync(OperatorId venue, CancellationToken cancellationToken = default)
    {
        var check = Start(venue);
        await Task.WhenAny(check, Task.Delay(Wait, time, cancellationToken));
        lock (_gate)
        {
            return _last.GetValueOrDefault(venue);
        }
    }

    private Task Start(OperatorId venue)
    {
        lock (_gate)
        {
            if (_running.TryGetValue(venue, out var running) && !running.IsCompleted)
            {
                return running;
            }

            var check = Task.Run(() => CheckAsync(venue));
            _running[venue] = check;
            return check;
        }
    }

    public void Release() => _stopped.Cancel();

    // Not the caller's token: the check outlives the page load that started it, and its venue calls carry their own timeouts.
    private async Task CheckAsync(OperatorId venue)
    {
        var cancellationToken = _stopped.Token;
        try
        {
            using var scope = scopes.CreateScope();
            var check = scope.ServiceProvider.GetRequiredService<OperatorStatusCheck>();
            var readiness = await check.ReadinessAsync(venue, cancellationToken);
            Publish(venue, new OperatorStatusSnapshot(readiness, check.LastBalance(venue)));
            Publish(venue, new OperatorStatusSnapshot(readiness, await check.BalanceAsync(venue, readiness, cancellationToken)));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopping is the normal way out of this loop, not a failure.
        }
    }

    private void Publish(OperatorId venue, OperatorStatusSnapshot snapshot)
    {
        lock (_gate)
        {
            _last[venue] = snapshot;
        }
    }
}