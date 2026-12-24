using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using System.Diagnostics;
using System.Security;

namespace SkinAuto.Client.Infrastructure.Notifications;

internal sealed class DesktopNotifier(ILogger<DesktopNotifier> logger) : IDesktopNotifier
{
    private const string AppId = "SkinAuto.Client";

    private const string AppName = "SkinAuto";

    // Toast images have to be a real file on disk; a missing one makes Windows drop the whole toast, so the
    // logo is only referenced when it is actually there.
    private static readonly string? LogoPath =
        File.Exists(Path.Combine(AppContext.BaseDirectory, "icon.png"))
            ? Path.Combine(AppContext.BaseDirectory, "icon.png")
            : null;

    public void Notify(string title, string body)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Run("powershell", ["-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-Command", WindowsToastScript(title, body)]);
            }
            else if (OperatingSystem.IsLinux())
            {
                Run("notify-send", [title, body]);
            }
            else if (OperatingSystem.IsMacOS())
            {
                Run("osascript", ["-e", $"display notification \"{AppleScript(body)}\" with title \"{AppleScript(title)}\""]);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.NotifyThrew(e);
        }
    }

    private void Run(string file, string[] arguments)
    {
        var info = new ProcessStartInfo(file) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        if (Process.Start(info) is { } process)
        {
            _ = ObserveAsync(process);
        }
    }

    // A notification that never appears used to leave no trace at all: the helper was started and forgotten.
    private async Task ObserveAsync(Process process)
    {
        using (process)
        {
            var error = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
            {
                logger.NotifyFailed(process.ExitCode, error.Trim());
            }
        }
    }

    // Windows silently drops a toast whose AppUserModelID it does not know, and an unpackaged app has no Start
    // shortcut to carry one - so the id is registered (idempotently) right before the toast is raised.
    private static string WindowsToastScript(string title, string body) =>
        $$"""
        $key = 'HKCU:\SOFTWARE\Classes\AppUserModelId\{{AppId}}'
        if (-not (Test-Path $key)) { New-Item -Path $key -Force > $null }
        Set-ItemProperty -Path $key -Name 'DisplayName' -Value '{{AppName}}'
        {{IconRegistration()}}
        [Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] > $null
        [Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime] > $null
        $xml = New-Object Windows.Data.Xml.Dom.XmlDocument
        $xml.LoadXml('<toast><visual><binding template="ToastGeneric">{{Logo()}}<text>{{Xml(title)}}</text><text>{{Xml(body)}}</text></binding></visual></toast>')
        $toast = New-Object Windows.UI.Notifications.ToastNotification $xml
        [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('{{AppId}}').Show($toast)
        """;

    private static string IconRegistration() =>
        LogoPath is null ? string.Empty : $"Set-ItemProperty -Path $key -Name 'IconUri' -Value '{LogoPath}'";

    private static string Logo() =>
        LogoPath is null ? string.Empty : $"<image placement=\"appLogoOverride\" src=\"file:///{LogoPath.Replace('\\', '/')}\"/>";

    private static string Xml(string value) => SecurityElement.Escape(value)?.Replace("'", "&apos;", StringComparison.Ordinal) ?? string.Empty;

    private static string AppleScript(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
}