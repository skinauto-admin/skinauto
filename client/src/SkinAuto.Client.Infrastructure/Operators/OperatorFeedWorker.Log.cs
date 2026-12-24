using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Operators;

internal static partial class OperatorFeedWorkerLog
{
    [LoggerMessage(EventId = 5001, Level = LogLevel.Information, Message = "Feed started for {ItemCount} watched item(s)")]
    public static partial void FeedStarted(this ILogger logger, int itemCount);

    [LoggerMessage(EventId = 5002, Level = LogLevel.Information, Message = "Feed stopped")]
    public static partial void FeedStopped(this ILogger logger);

    [LoggerMessage(EventId = 5003, Level = LogLevel.Warning, Message = "Feed failed to start; falling back to polling")]
    public static partial void FeedStartFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 5004, Level = LogLevel.Warning, Message = "Feed sync failed; retrying on the next tick")]
    public static partial void SyncFailed(this ILogger logger, Exception exception);
}