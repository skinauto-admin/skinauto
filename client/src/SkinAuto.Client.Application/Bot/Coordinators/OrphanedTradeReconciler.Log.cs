using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Bot.Coordinators;

internal static partial class OrphanedTradeReconcilerLog
{
    [LoggerMessage(EventId = 2300, Level = LogLevel.Information, Message = "Startup reconcile cancelled {Count} resting order(s) for {Operator}")]
    public static partial void OrdersReconciled(this ILogger logger, OperatorId @operator, int count);

    [LoggerMessage(EventId = 2301, Level = LogLevel.Information, Message = "Startup reconcile removed {Count} resting listing(s) for {Operator}")]
    public static partial void ListingsReconciled(this ILogger logger, OperatorId @operator, int count);

    [LoggerMessage(EventId = 2302, Level = LogLevel.Warning, Message = "Startup reconcile could not reach {Operator}; the ordinary passes will retry")]
    public static partial void ReconcileFailed(this ILogger logger, OperatorId @operator, Exception exception);
}