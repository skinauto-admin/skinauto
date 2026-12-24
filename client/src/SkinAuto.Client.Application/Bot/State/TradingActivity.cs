using SkinAuto.Client.Application.Profiles;

namespace SkinAuto.Client.Application.Bot.State;

// Is anything trading, anywhere? Every profile has its own IBotState, but the tray has one icon for the whole app, so
// somebody has to answer for all of them at once.
//
// Reads through ProfileServices rather than keeping its own copy of each profile's flag: a cached flag for a profile
// that is later deleted would keep the icon green forever, and "which profiles still exist" is a question the runtime
// already answers. Profiles nobody has started have no state and are correctly absent.
public sealed class TradingActivity
{
    private readonly ProfileServices _runtime;
    private readonly Lock _gate = new();
    private bool _last;

    public TradingActivity(ProfileServices runtime)
    {
        _runtime = runtime;

        // Deleting the one trading profile, or signing out, drops its state without anything raising Changed - so the
        // flip to "nothing is trading" has no other way to arrive, and the icon would stay green until some unrelated
        // profile happened to start and stop.
        runtime.Dropped += Reevaluate;
    }

    // Raised only when the answer for the whole app flips. The underlying states change on every listing and every
    // venue pass, and redrawing the icon for those would be churn nobody can see.
    public event Action? Changed;

    public bool AnyTrading => _runtime.AllExisting<IBotState>().Any(state => state.Current.IsTrading);

    public TrayState State => AnyTrading ? TrayState.Running : TrayState.Idle;

    // Called from each profile's bot state whenever it changes. Cheap enough to re-read every profile: there are a
    // handful, and each answer is an in-memory field behind a lock.
    public void Reevaluate()
    {
        bool flipped;
        lock (_gate)
        {
            var now = AnyTrading;
            flipped = now != _last;
            _last = now;
        }

        if (flipped)
        {
            Changed?.Invoke();
        }
    }
}