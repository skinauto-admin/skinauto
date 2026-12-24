namespace SkinAuto.Client.Application.Ports;

// What the icon says the bot is doing. Two states rather than one per venue: at 16px a tray icon can carry "running or
// not" and nothing finer.
public enum TrayState
{
    Idle,
    Running,
}

// A status icon in the OS notification area, where the platform has one. Only Windows does today, so everywhere else
// this is the null implementation and `IsSupported` is false - which is also what the settings screen reads to decide
// whether the close-behaviour toggle exists at all, rather than testing the OS in the frontend.
//
// The icon is shown for the whole life of the app and is not tied to the close-behaviour setting: it is a status
// readout and a way into the app, both of which are worth having whether or not closing the window quits.
public interface ITrayIcon
{
    // False when no icon can be shown. The window must never be hidden in that case: with no icon to restore through,
    // a hidden window is an unreachable one.
    bool IsSupported { get; }

    // True once an icon is actually in the tray. Distinct from IsSupported: the platform can support one and the call
    // can still fail, and hiding the window on that assumption is what would strand the user.
    bool IsVisible { get; }

    void Show(TrayMenu menu);

    void SetState(TrayState state);

    void Stop();
}

// What the icon's menu does when clicked. The shell owns these actions; the icon only reports which one was chosen.
public sealed record TrayMenu(
    Action Open,
    Func<bool> IsBuying,
    Func<bool> IsSelling,
    Action ToggleBuying,
    Action ToggleSelling,
    Action Exit);

public sealed class NullTrayIcon : ITrayIcon
{
    public bool IsSupported => false;

    public bool IsVisible => false;

    public void Show(TrayMenu menu)
    {
    }

    public void SetState(TrayState state)
    {
    }

    public void Stop()
    {
    }
}