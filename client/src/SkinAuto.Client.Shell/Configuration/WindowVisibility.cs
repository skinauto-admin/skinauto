using Photino.NET;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SkinAuto.Client.Shell.Configuration;

// Photino can minimize but not hide - it has no Hide/Visible of any kind, and its IconFile cannot even be changed once
// the window exists. Going to the tray properly means leaving the taskbar too, so on Windows we reach the handle
// directly, exactly as WindowChrome already does for the title-bar colours.
//
// Only ever called when a tray icon is actually in the tray: a hidden window with no icon to restore it through is one
// the user cannot reach at all.
internal static partial class WindowVisibility
{
    private const int SwHide = 0;
    private const int SwShow = 5;
    private const int SwRestore = 9;

    public static void Hide(PhotinoWindow window)
    {
        if (OperatingSystem.IsWindows() && window.WindowHandle != IntPtr.Zero)
        {
            ShowWindow(window.WindowHandle, SwHide);
        }
    }

    public static void Restore(PhotinoWindow window)
    {
        if (!OperatingSystem.IsWindows() || window.WindowHandle == IntPtr.Zero)
        {
            return;
        }

        ShowWindow(window.WindowHandle, SwShow);
        // A window hidden while minimized comes back minimized, so the restore has to be explicit rather than implied
        // by making it visible again.
        ShowWindow(window.WindowHandle, SwRestore);
        SetForegroundWindow(window.WindowHandle);
    }

    [SupportedOSPlatform("windows")]
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(IntPtr hwnd, int command);

    [SupportedOSPlatform("windows")]
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr hwnd);
}