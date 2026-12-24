namespace SkinAuto.Client.Shell.Configuration;

// A second launch cannot run - the first holds the instance lock - but whoever clicked the shortcut wants the app in front
// of them, and the first may be hidden in the tray. So the second launch only signals, and the first restores its window.
internal static class InstanceActivation
{
    private const string EventName = @"Local\SkinAuto.Client.Activate";

    // False when nothing is listening: no instance is running, or one is on its way out (it stops listening as its
    // window closes), which is the update relaunch the caller then waits out.
    public static bool TrySignalRunning()
    {
        // Named events are Windows-only; elsewhere a second launch keeps the old wait-then-exit behaviour.
        if (!OperatingSystem.IsWindows() || !EventWaitHandle.TryOpenExisting(EventName, out var signal))
        {
            return false;
        }

        using (signal)
        {
            signal.Set();
        }

        return true;
    }

    public static IDisposable? Listen(Action activate)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        var registration = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => activate(), null, Timeout.Infinite, executeOnlyOnce: false);
        return new Listener(signal, registration);
    }

    private sealed class Listener(EventWaitHandle signal, RegisteredWaitHandle registration) : IDisposable
    {
        public void Dispose()
        {
            registration.Unregister(null);
            signal.Dispose();
        }
    }
}