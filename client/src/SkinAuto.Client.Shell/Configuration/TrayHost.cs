using Photino.NET;
using SkinAuto.Client.Application.Bot.Commands;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;

namespace SkinAuto.Client.Shell.Configuration;

// Everything the tray icon needs from the running app: what the bot is doing, how to toggle it, and how to get the
// window back. Lives in the shell because only the shell owns a window and a host to stop.
internal sealed class TrayHost(WebApplication app, PhotinoWindow window, Action quit)
{
    private readonly ITrayIcon _tray = app.Services.GetRequiredService<ITrayIcon>();
    private readonly TradingActivity _activity = app.Services.GetRequiredService<TradingActivity>();

    // Set when the user picks Exit, so the closing handler lets that close through instead of sending it to the tray.
    private bool _quitting;

    public bool IsVisible => _tray.IsVisible;

    public void Start()
    {
        if (!_tray.IsSupported)
        {
            return;
        }

        _tray.Show(new TrayMenu(
            Open: Restore,
            IsBuying: () => Status().Buying,
            IsSelling: () => Status().Selling,
            ToggleBuying: () => Toggle(buying: true),
            ToggleSelling: () => Toggle(buying: false),
            Exit: Quit));

        _tray.SetState(_activity.State);
        _activity.Changed += OnActivityChanged;
    }

    /// True when the close was swallowed and the window went to the tray instead. False means let it close.
    public bool HandleClosing()
    {
        // Two separate questions, and both have to be yes. The setting is the user's choice; IsVisible is the safety
        // rule, because hiding a window with no icon to come back through leaves it reachable only via Task Manager.
        if (_quitting || !_tray.IsVisible || !KeepRunningOnClose())
        {
            return false;
        }

        WindowVisibility.Hide(window);
        return true;
    }

    public void Stop()
    {
        _activity.Changed -= OnActivityChanged;
        _tray.Stop();
    }

    private void OnActivityChanged() => _tray.SetState(_activity.State);

    private void Restore() => window.Invoke(() => WindowVisibility.Restore(window));

    private void Quit()
    {
        _quitting = true;
        // Back onto the UI thread: closing a window from the tray's own message pump is a cross-thread call into the
        // webview, and the graceful stop that cancels orders hangs off the close.
        window.Invoke(() =>
        {
            WindowVisibility.Restore(window);
            quit();
        });
    }

    private BotStatus Status()
    {
        // Read through the runtime rather than a scope: the menu is built on the tray thread, and a profile nobody has
        // started has no engine to ask - which is exactly the Idle answer, at no cost.
        if (app.Services.GetRequiredService<IViewedProfile>().Current is not { } profile)
        {
            return BotStatus.Idle;
        }

        return app.Services.GetRequiredService<ProfileServices>().Existing<IBotState>(profile)?.Current ?? BotStatus.Idle;
    }

    private bool KeepRunningOnClose()
    {
        using var scope = app.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync().GetAwaiter().GetResult().KeepRunningOnClose;
    }

    // Start refuses when the account is not ready (Steam offline, key unset). From a menu there is no page to show that
    // on, so the reason goes to a desktop notification - otherwise the click looks like it did nothing.
    private void Toggle(bool buying)
    {
        var status = Status();
        var running = buying ? status.Buying : status.Selling;

        try
        {
            using var scope = app.Services.CreateScope();
            var services = scope.ServiceProvider;
            Task task = (buying, running) switch
            {
                (true, false) => services.GetRequiredService<StartBuyingHandler>().HandleAsync(),
                (true, true) => services.GetRequiredService<StopBuyingHandler>().HandleAsync(),
                (false, false) => services.GetRequiredService<StartSellingHandler>().HandleAsync(),
                (false, true) => services.GetRequiredService<StopSellingHandler>().HandleAsync(),
            };

            task.GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            app.Services.GetRequiredService<IDesktopNotifier>().Notify("SkinAuto", e.Message);
        }
    }
}