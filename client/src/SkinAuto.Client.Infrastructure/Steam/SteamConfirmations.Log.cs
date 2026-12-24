using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Steam;

internal static partial class SteamConfirmationsLog
{
    [LoggerMessage(EventId = 6201, Level = LogLevel.Information, Message = "mobileconf listed {Count} confirmation(s) as type:creator_id [{Entries}]")]
    public static partial void Listed(this ILogger logger, int count, string entries);

    [LoggerMessage(EventId = 6204, Level = LogLevel.Debug, Message = "mobileconf listed nothing pending")]
    public static partial void ListedNone(this ILogger logger);

    [LoggerMessage(EventId = 6202, Level = LogLevel.Warning, Message = "mobileconf rejected the list request; pending rows left untouched")]
    public static partial void ListRejected(this ILogger logger);

    [LoggerMessage(EventId = 6203, Level = LogLevel.Debug, Message = "mobileconf skipped: no usable Steam session")]
    public static partial void NoSession(this ILogger logger);
}