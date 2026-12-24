namespace SkinAuto.Client.Infrastructure.Platform;

// A closed app finishes taking its trades down after its window is gone, and a new launch may open meanwhile - the
// instance lock is released at the window's close. The new session must not trade until that cleanup ends: the market's
// cancel-all is per game, so a late cancel from the old process would take down orders the new one had just placed.
// The closing process holds this for the length of its cleanup, and the new one's startup checks wait on it.
public static class ShutdownHandoff
{
    private const string Name = @"Local\SkinAuto.Client.ShutdownCleanup";

    // Past the teardown's own budget, so only a hung process is waited out rather than a slow market.
    private static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(4);

    /// Release on the thread that took it - a mutex belongs to its thread.
    public static IDisposable Hold()
    {
        var mutex = new Mutex(false, Name);
        try
        {
            if (mutex.WaitOne(TimeSpan.Zero))
            {
                return new Held(mutex);
            }
        }
        catch (AbandonedMutexException)
        {
            return new Held(mutex);
        }

        // An older session is still cleaning up; the next launch waits on that one, which outlasts this.
        mutex.Dispose();
        return new Held(null);
    }

    public static Task WaitForPreviousAsync(CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            using var mutex = new Mutex(false, Name);
            try
            {
                if (mutex.WaitOne(MaxWait))
                {
                    mutex.ReleaseMutex();
                }
            }
            catch (AbandonedMutexException)
            {
                // The old process died mid-cleanup; its profile stays dirty, which the startup sweep handles.
                mutex.ReleaseMutex();
            }
        }, cancellationToken);

    private sealed class Held(Mutex? mutex) : IDisposable
    {
        public void Dispose()
        {
            if (mutex is null)
            {
                return;
            }

            mutex.ReleaseMutex();
            mutex.Dispose();
        }
    }
}