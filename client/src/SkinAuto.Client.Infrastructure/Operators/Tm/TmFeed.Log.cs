using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

internal static partial class TmFeedLog
{
    [LoggerMessage(EventId = 6001, Level = LogLevel.Information, Message = "Market websocket connected")]
    public static partial void Connected(this ILogger logger);

    [LoggerMessage(EventId = 6002, Level = LogLevel.Information, Message = "Market websocket disconnected")]
    public static partial void Disconnected(this ILogger logger);
}