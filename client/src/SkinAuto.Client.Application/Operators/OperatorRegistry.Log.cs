using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Operators;

internal static partial class OperatorRegistryLog
{
    [LoggerMessage(
        EventId = 7001,
        Level = LogLevel.Warning,
        Message = "Readiness check for operator {Operator} threw; treating it as not ready for this cycle")]
    public static partial void ReadinessCheckFailed(this ILogger logger, OperatorId @operator, Exception exception);
}