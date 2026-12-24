using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SkinAuto.Client.Infrastructure.Platform.Tray;

// The notification-area icon, straight onto Shell_NotifyIcon. Photino owns the app's only real window and its message
// loop, so this runs its own message-only window on its own thread: subclassing Photino's WndProc to borrow it would
// put us in the middle of the webview's messages for no gain.
//
// Everything that touches the icon or the menu is marshalled onto that thread through PostMessage. A popup menu in
// particular belongs to the thread that owns the window - calling TrackPopupMenuEx from the caller's thread returns
// immediately and shows nothing.
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsTrayIcon(string workingIconPath, string idleIconPath, ILogger<WindowsTrayIcon> logger)
    : ITrayIcon, IDisposable
{
    private const string ClassName = "SkinAutoTrayHost";
    private const uint TrayId = 1;

    private const int WmApp = 0x8000;
    private const int WmTrayCallback = WmApp + 1;
    private const int WmTraySync = WmApp + 2;
    private const int WmTrayQuit = WmApp + 3;

    private const int WmDestroy = 0x0002;
    private const int WmLButtonUp = 0x0202;
    private const int WmLButtonDblClk = 0x0203;
    private const int WmRButtonUp = 0x0205;

    private const int NimAdd = 0;
    private const int NimModify = 1;
    private const int NimDelete = 2;
    private const int NifMessage = 0x01;
    private const int NifIcon = 0x02;
    private const int NifTip = 0x04;

    private const int ImageIcon = 1;
    private const int LrLoadFromFile = 0x0010;
    private const int SmCxSmIcon = 49;
    private const int SmCySmIcon = 50;

    private const int MfString = 0x0000;
    private const int MfSeparator = 0x0800;
    private const int TpmRightButton = 0x0002;
    private const int TpmReturnCmd = 0x0100;

    private const int IdOpen = 1;
    private const int IdToggleBuying = 2;
    private const int IdToggleSelling = 3;
    private const int IdExit = 4;

    private static readonly IntPtr HwndMessage = new(-3);

    private readonly Lock _gate = new();

    private WndProc? _wndProc;
    private Thread? _pump;
    private IntPtr _hwnd;
    private IntPtr _workingIcon;
    private IntPtr _idleIcon;
    private TrayMenu? _menu;
    private TrayState _state = TrayState.Idle;
    private uint _taskbarCreated;
    private bool _disposed;
    private volatile bool _added;

    public bool IsSupported => true;

    public bool IsVisible => _added;

    public void Show(TrayMenu menu)
    {
        lock (_gate)
        {
            if (_pump is not null || _disposed)
            {
                return;
            }

            _menu = menu;
            // Foreground thread would keep the process alive after the window closes; the host owns the lifetime here.
            _pump = new Thread(Pump) { IsBackground = true, Name = "tray-icon" };
            _pump.SetApartmentState(ApartmentState.STA);
            _pump.Start();
        }
    }

    public void SetState(TrayState state)
    {
        _state = state;
        Sync();
    }

    public void Stop()
    {
        var hwnd = _hwnd;
        if (hwnd != IntPtr.Zero)
        {
            PostMessageW(hwnd, WmTrayQuit, IntPtr.Zero, IntPtr.Zero);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
        _pump?.Join(TimeSpan.FromSeconds(2));
    }

    // Everything that touches the icon has to happen on the thread owning the window, so callers only ever ask for a
    // reconcile. A call arriving before the pump is up needs no handling: the pump reconciles once as it starts.
    private void Sync()
    {
        var hwnd = _hwnd;
        if (hwnd != IntPtr.Zero)
        {
            PostMessageW(hwnd, WmTraySync, IntPtr.Zero, IntPtr.Zero);
        }
    }

    private void Pump()
    {
        try
        {
            // Held for the life of the thread: the runtime does not root a delegate that only native code holds, and a
            // collected WndProc is a crash the moment the shell sends the icon a message.
            _wndProc = WindowProc;
            var module = GetModuleHandleW(null);
            var windowClass = new WndClassEx
            {
                cbSize = Marshal.SizeOf<WndClassEx>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                hInstance = module,
                lpszClassName = ClassName,
            };

            // 1410 is "class already registered", which is the benign case after a restart within one process.
            if (RegisterClassExW(ref windowClass) == 0 && Marshal.GetLastWin32Error() is var registerError and not 0 and not 1410)
            {
                logger.TrayFailed("RegisterClassEx", registerError);
                return;
            }

            _hwnd = CreateWindowExW(0, ClassName, ClassName, 0, 0, 0, 0, 0, HwndMessage, IntPtr.Zero, module, IntPtr.Zero);
            if (_hwnd == IntPtr.Zero)
            {
                logger.TrayFailed("CreateWindowEx", Marshal.GetLastWin32Error());
                return;
            }

            // Explorer broadcasts this after it restarts, and every icon that was in the tray has to add itself again.
            // Without it the icon is gone for the rest of the session and the window can no longer be reopened.
            _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");

            _workingIcon = LoadIcon(workingIconPath);
            _idleIcon = LoadIcon(idleIconPath);
            Reconcile();

            while (GetMessageW(out var message, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref message);
                DispatchMessageW(ref message);
            }
        }
        catch (Exception e)
        {
            logger.TrayThrew(e);
        }
        finally
        {
            Cleanup();
        }
    }

    private IntPtr WindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == _taskbarCreated && _taskbarCreated != 0)
        {
            // Explorer forgot every icon, so ours is gone whatever we thought.
            _added = false;
            Reconcile();
            return IntPtr.Zero;
        }

        switch (message)
        {
            case WmTrayCallback:
                OnTrayMessage((int)lParam);
                return IntPtr.Zero;

            case WmTraySync:
                Reconcile();
                return IntPtr.Zero;

            case WmTrayQuit:
                DestroyWindow(hwnd);
                return IntPtr.Zero;

            case WmDestroy:
                PostQuitMessage(0);
                return IntPtr.Zero;

            default:
                return DefWindowProcW(hwnd, message, wParam, lParam);
        }
    }

    private void OnTrayMessage(int mouseMessage)
    {
        switch (mouseMessage)
        {
            case WmLButtonUp:
            case WmLButtonDblClk:
                Invoke(_menu?.Open);
                break;

            case WmRButtonUp:
                ShowMenu();
                break;

            default:
                break;
        }
    }

    private void ShowMenu()
    {
        if (_menu is not { } menu)
        {
            return;
        }

        var popup = CreatePopupMenu();
        if (popup == IntPtr.Zero)
        {
            return;
        }

        try
        {
            AppendMenuW(popup, MfString, IdOpen, "Open");
            AppendMenuW(popup, MfSeparator, 0, null);
            AppendMenuW(popup, MfString, IdToggleBuying, Invoke(menu.IsBuying) ? "Stop buying" : "Start buying");
            AppendMenuW(popup, MfString, IdToggleSelling, Invoke(menu.IsSelling) ? "Stop selling" : "Start selling");
            AppendMenuW(popup, MfSeparator, 0, null);
            AppendMenuW(popup, MfString, IdExit, "Exit");

            // Both quirks are load-bearing: without the foreground call the menu never takes focus and so never
            // dismisses when the user clicks elsewhere, and without the trailing null post it can be left on screen.
            SetForegroundWindow(_hwnd);
            GetCursorPos(out var cursor);
            var chosen = TrackPopupMenuEx(popup, TpmRightButton | TpmReturnCmd, cursor.X, cursor.Y, _hwnd, IntPtr.Zero);
            PostMessageW(_hwnd, 0, IntPtr.Zero, IntPtr.Zero);

            switch (chosen)
            {
                case IdOpen:
                    Invoke(menu.Open);
                    break;
                case IdToggleBuying:
                    Invoke(menu.ToggleBuying);
                    break;
                case IdToggleSelling:
                    Invoke(menu.ToggleSelling);
                    break;
                case IdExit:
                    Invoke(menu.Exit);
                    break;
                default:
                    break;
            }
        }
        finally
        {
            DestroyMenu(popup);
        }
    }

    // Add the first time, modify after. Tracked rather than assumed, because the shell can forget the icon out from
    // under us - an Explorer restart is the ordinary case - and a modify against a forgotten icon does nothing.
    private void Reconcile() => AddOrUpdate(_added ? NimModify : NimAdd);

    private void AddOrUpdate(int action)
    {
        var icon = _state == TrayState.Running ? _workingIcon : _idleIcon;
        var data = new NotifyIconData
        {
            cbSize = Marshal.SizeOf<NotifyIconData>(),
            hWnd = _hwnd,
            uID = TrayId,
            uFlags = NifMessage | NifIcon | NifTip,
            uCallbackMessage = WmTrayCallback,
            hIcon = icon,
            szTip = _state == TrayState.Running ? "SkinAuto running" : "SkinAuto idle",
        };

        if (Shell_NotifyIconW(action, ref data))
        {
            _added = true;
            return;
        }

        // A modify against an icon the shell has forgotten fails; adding it back is the documented recovery and is
        // what keeps the icon alive across an Explorer restart we somehow missed the broadcast for.
        if (action == NimModify && Shell_NotifyIconW(NimAdd, ref data))
        {
            _added = true;
            return;
        }

        _added = false;
        logger.TrayFailed($"Shell_NotifyIcon({action})", Marshal.GetLastWin32Error());
    }

    private IntPtr LoadIcon(string path)
    {
        var handle = LoadImageW(
            IntPtr.Zero, path, ImageIcon, GetSystemMetrics(SmCxSmIcon), GetSystemMetrics(SmCySmIcon), LrLoadFromFile);
        if (handle == IntPtr.Zero)
        {
            logger.TrayIconMissing(path, Marshal.GetLastWin32Error());
        }

        return handle;
    }

    private void Cleanup()
    {
        if (_hwnd != IntPtr.Zero)
        {
            var data = new NotifyIconData { cbSize = Marshal.SizeOf<NotifyIconData>(), hWnd = _hwnd, uID = TrayId };
            Shell_NotifyIconW(NimDelete, ref data);
            _hwnd = IntPtr.Zero;
        }

        foreach (var icon in new[] { _workingIcon, _idleIcon }.Where(i => i != IntPtr.Zero))
        {
            DestroyIcon(icon);
        }

        _workingIcon = IntPtr.Zero;
        _idleIcon = IntPtr.Zero;
        _added = false;
    }

    // A handler that throws would unwind into native code and take the process with it. The tray is a convenience.
    // Losing it must never lose the app.
    private void Invoke(Action? action)
    {
        try
        {
            action?.Invoke();
        }
        catch (Exception e)
        {
            logger.TrayThrew(e);
        }
    }

    private bool Invoke(Func<bool> predicate)
    {
        try
        {
            return predicate();
        }
        catch (Exception e)
        {
            logger.TrayThrew(e);
            return false;
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr WndProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public int cbSize;
        public int style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpszMenuName;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public int uFlags;
        public int uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public int dwState;
        public int dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public int uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public int dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public int time;
        public Point pt;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassExW(ref WndClassEx windowClass);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(
        int exStyle, string className, string windowName, int style, int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DefWindowProcW(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetMessageW(out Msg message, IntPtr hwnd, uint filterMin, uint filterMax);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TranslateMessage(ref Msg message);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DispatchMessageW(ref Msg message);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern void PostQuitMessage(int exitCode);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessageW(string message);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImageW(IntPtr instance, string name, int type, int cx, int cy, int load);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AppendMenuW(IntPtr menu, int flags, int id, string? item);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int TrackPopupMenuEx(IntPtr menu, int flags, int x, int y, IntPtr hwnd, IntPtr parameters);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIconW(int message, ref NotifyIconData data);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandleW(string? moduleName);
}