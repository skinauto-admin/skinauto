using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Platform.Tray;

internal static partial class WindowsTrayIconLog
{
    [LoggerMessage(EventId = 6261, Level = LogLevel.Warning, Message = "Tray icon call {Call} failed with Win32 error {Error}")]
    public static partial void TrayFailed(this ILogger logger, string call, int error);

    [LoggerMessage(EventId = 6262, Level = LogLevel.Warning, Message = "Tray icon file {Path} could not be loaded (Win32 error {Error})")]
    public static partial void TrayIconMissing(this ILogger logger, string path, int error);

    [LoggerMessage(EventId = 6263, Level = LogLevel.Warning, Message = "Tray icon threw")]
    public static partial void TrayThrew(this ILogger logger, Exception exception);
}