using Photino.NET;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SkinAuto.Client.Shell.Configuration;

internal static partial class WindowChrome
{
    private const int CaptionColor = 35;
    private const int TextColor = 36;
    private const int BorderColor = 34;

    private const uint Caption = 0x00507A1E;
    private const uint Text = 0x00FFFFFF;
    private const uint Border = 0x003F6017;

    public static void ApplyBrandTheme(PhotinoWindow window)
    {
        if (!OperatingSystem.IsWindows() || window.WindowHandle == IntPtr.Zero)
        {
            return;
        }

        Apply(window.WindowHandle);
    }

    [SupportedOSPlatform("windows")]
    private static void Apply(IntPtr hwnd)
    {
        SetColor(hwnd, CaptionColor, Caption);
        SetColor(hwnd, TextColor, Text);
        SetColor(hwnd, BorderColor, Border);
    }

    private static void SetColor(IntPtr hwnd, int attribute, uint color)
    {
        var value = color;
        DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(uint));
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref uint value, int size);
}