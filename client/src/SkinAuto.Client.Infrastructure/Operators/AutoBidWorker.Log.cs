using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Operators;

internal static partial class AutoBidWorkerLog
{
    [LoggerMessage(EventId = 5101, Level = LogLevel.Warning, Message = "Auto-bid pass failed; retrying next tick")]
    public static partial void CycleFailed(this ILogger logger, Exception exception);
}