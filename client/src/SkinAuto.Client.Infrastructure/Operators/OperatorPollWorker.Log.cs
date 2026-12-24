using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Operators;

internal static partial class OperatorPollWorkerLog
{
    [LoggerMessage(EventId = 5201, Level = LogLevel.Warning, Message = "Market scan failed; retrying next tick")]
    public static partial void ScanFailed(this ILogger logger, Exception exception);
}