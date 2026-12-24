using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Operators.Queries;

internal static partial class GetOperatorLog
{
    [LoggerMessage(
        EventId = 7002,
        Level = LogLevel.Warning,
        Message = "Readiness check for operator {Operator} threw while building its card; reporting it as unreachable")]
    public static partial void ReadinessFailed(this ILogger logger, OperatorId @operator, Exception exception);
}