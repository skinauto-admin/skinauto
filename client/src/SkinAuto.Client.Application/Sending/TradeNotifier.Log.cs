using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Application.Sending;

internal static partial class TradeNotifierLog
{
    [LoggerMessage(EventId = 6291, Level = LogLevel.Warning, Message = "Could not show the '{Title}' notification")]
    public static partial void NotifyFailed(this ILogger logger, string title, Exception exception);
}