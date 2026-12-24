using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Notifications;

internal static partial class DesktopNotifierLog
{
    [LoggerMessage(EventId = 6221, Level = LogLevel.Warning, Message = "Desktop notification helper exited with {ExitCode}: {Error}")]
    public static partial void NotifyFailed(this ILogger logger, int exitCode, string error);

    [LoggerMessage(EventId = 6222, Level = LogLevel.Warning, Message = "Desktop notification could not be raised")]
    public static partial void NotifyThrew(this ILogger logger, Exception exception);
}