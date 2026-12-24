using System.Collections.Concurrent;

namespace SkinAuto.Client.Application.Profiles;

/// What a per-profile service implements to hear that its profile is gone - deleted, or its account signed out. Not
/// IDisposable: AddPerProfile resolves through a scoped factory, and the container disposes whatever such a factory returns
/// as soon as the first scope that asked for it ends.
public interface IProfileBound
{
    void Release();
}

// One instance of each per-profile service, per profile. These were plain singletons when an account had one profile.
// This is what that lifetime becomes when it has several. Registered through AddPerProfile, resolved by whichever
// profile the current scope is open on.
public sealed class ProfileServices
{
    private readonly ConcurrentDictionary<(Guid Profile, Type Service), Lazy<object>> _instances = new();

    /// Raised once per drop, for aggregates taken over every profile at once. A state that has been removed is in no
    /// position to announce that it is gone, and its last value was very likely the one the aggregate was reporting.
    public event Action? Dropped;

    // Lazy, so two scopes racing for the same profile's order book get one book rather than two - the second would keep
    // a ledger nothing ever reads.
    public T For<T>(Guid profileId, Func<T> create) where T : notnull =>
        (T)_instances.GetOrAdd((profileId, typeof(T)), _ => new Lazy<object>(() => create())).Value;

    /// The instance this profile already has, or null if nothing has asked for one yet. Never builds one: for a ledger or
    /// a bot state, "nobody has asked" and "nothing is happening there" are the same answer, and the list of profiles
    /// wants that answer without starting an engine per row.
    public T? Existing<T>(Guid profileId) where T : class =>
        _instances.TryGetValue((profileId, typeof(T)), out var instance) && instance.IsValueCreated ? (T)instance.Value : null;

    /// Every profile that already has one of these, for the questions asked of all profiles at once rather than of a
    /// named one. Same "never builds one" rule as Existing: a profile nobody has started simply is not in the answer.
    public IEnumerable<T> AllExisting<T>() where T : class =>
        _instances.Where(e => e.Key.Service == typeof(T) && e.Value.IsValueCreated).Select(e => (T)e.Value.Value);

    /// A deleted profile leaves nothing behind: no ledger, no schedule, no cached session.
    public void Forget(Guid profileId) => Drop(key => key.Profile == profileId);

    /// Signing out of the account drops every profile's state rather than resetting each one - there is no partial
    /// state worth keeping when the account it belonged to is gone.
    public void Clear() => Drop(_ => true);

    private void Drop(Func<(Guid Profile, Type Service), bool> matches)
    {
        foreach (var key in _instances.Keys.Where(matches).ToList())
        {
            if (_instances.TryRemove(key, out var instance) && instance.IsValueCreated && instance.Value is IProfileBound bound)
            {
                bound.Release();
            }
        }

        Dropped?.Invoke();
    }
}