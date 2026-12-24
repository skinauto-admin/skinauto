using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Infrastructure.Operators;

internal static partial class OperatorPresenceWorkerLog
{
    [LoggerMessage(EventId = 5301, Level = LogLevel.Information, Message = "Pinged online for {Operator} (online: {Online})")]
    public static partial void Pinged(this ILogger logger, OperatorId @operator, bool online);

    [LoggerMessage(EventId = 5302, Level = LogLevel.Warning, Message = "Online ping failed; retrying next tick")]
    public static partial void PingFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 5303, Level = LogLevel.Information, Message = "Went offline for {Operator}")]
    public static partial void WentOffline(this ILogger logger, OperatorId @operator);

    [LoggerMessage(EventId = 5304, Level = LogLevel.Warning, Message = "Go-offline failed for {Operator}")]
    public static partial void OfflineFailed(this ILogger logger, OperatorId @operator, Exception exception);
}