using Photino.NET;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Infrastructure.Platform;

namespace SkinAuto.Client.Shell.Configuration;

internal static class ShellRuntimeConfiguration
{
    /// windowClosed frees the single-instance lock: everything after it is cleanup, which must not keep a new launch out.
    public static void RunClientShell(this WebApplication app, Action? windowClosed = null)
    {
        // A console close (the terminal's X, or the launching shell dying) does not return from WaitForClose() or reach
        // app.Run()'s own shutdown, so the graceful stop - which is what cancels resting listings and orders - is skipped
        // and they are left on a real account. ProcessExit is the one hook the runtime still raises on that path; it runs
        // the same StopAsync best-effort, guarded so the normal path does not stop twice. It is not a full guarantee (a
        // hard kill gets nothing), which is why startup reconciliation is the real backstop.
        StopOnce stop = new(app);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => stop.Invoke();

        if (Environment.GetEnvironmentVariable("SKINAUTO_HEADLESS") == "1")
        {
            app.Run();
            return;
        }

        var secret = app.Services.GetRequiredService<SharedSecret>();
        app.StartAsync().GetAwaiter().GetResult();

        var isDevelopment = app.Environment.IsDevelopment();
        var address = isDevelopment ? "http://localhost:3000" : app.Urls.First();
        var iconPath = Path.Combine(AppContext.BaseDirectory, "icon.ico");
        var photino = new PhotinoWindow()
            .SetTitle("SkinAuto")
            .SetUseOsDefaultSize(false)
            .SetSize(1280, 860)
            .SetMinSize(640, 560)
            .SetUseOsDefaultLocation(true)
            .SetContextMenuEnabled(isDevelopment)
            .SetIconFile(iconPath);

        TrayHost? tray = null;
        IDisposable? activation = null;
        photino
            .RegisterWindowCreatedHandler((sender, _) =>
            {
                if (sender is not PhotinoWindow window)
                {
                    return;
                }

                WindowChrome.ApplyBrandTheme(window);

                // After creation, because the tray's Open has to have a window to bring back and the close handler a
                // handle to hide.
                tray = new TrayHost(app, window, () => window.Close());
                tray.Start();
                activation = InstanceActivation.Listen(() => window.Invoke(() => WindowVisibility.Restore(window)));
            })
            // True cancels the close. The window then goes to the tray instead of taking the engine down with it -
            // but only when an icon is actually there to get back through, which TrayHost is what decides.
            .RegisterWindowClosingHandler((_, _) => tray?.HandleClosing() ?? false)
            .Load($"{address}/?s={secret.Value}")
            .WaitForClose();

        // First, so a launch from here on starts its own window rather than signalling this one, which is gone.
        activation?.Dispose();

        // The stop below takes every profile's trades down and can spend minutes on a slow market, with no window left to
        // show for it. So a new launch may open meanwhile, and only its trading waits for this cleanup (ShutdownHandoff).
        using (ShutdownHandoff.Hold())
        {
            windowClosed?.Invoke();
            tray?.Stop();
            stop.Invoke();
        }

        using var scope = app.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IUpdateInstaller>().ApplyPendingOnExit();
    }

    // StopAsync must run exactly once: the window-close path calls it directly, and ProcessExit calls it for a console
    // close - but on a normal exit both fire, and stopping a stopped host throws. First caller wins.
    private sealed class StopOnce(WebApplication app)
    {
        private int _stopped;

        public void Invoke()
        {
            if (Interlocked.Exchange(ref _stopped, 1) == 0)
            {
                app.StopAsync().GetAwaiter().GetResult();
            }
        }
    }
}