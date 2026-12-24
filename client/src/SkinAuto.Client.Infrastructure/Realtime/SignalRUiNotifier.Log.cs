using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Realtime;

internal static partial class SignalRUiNotifierLog
{
    [LoggerMessage(EventId = 6101, Level = LogLevel.Warning, Message = "Failed to push a UI update")]
    public static partial void UiPushFailed(this ILogger logger, Exception e);
}