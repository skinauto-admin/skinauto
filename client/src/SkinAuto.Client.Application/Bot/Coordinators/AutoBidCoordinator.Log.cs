using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Bot.Coordinators;

internal static partial class AutoBidCoordinatorLog
{
    [LoggerMessage(EventId = 2002, Level = LogLevel.Information, Message = "Placed order {Operator} {Hash} at {Price} (qty {Quantity})")]
    public static partial void OrderPlaced(this ILogger logger, OperatorId @operator, string hash, decimal price, int quantity);

    [LoggerMessage(EventId = 2003, Level = LogLevel.Information, Message = "Removed stale order {Operator} {Hash}")]
    public static partial void OrderRemoved(this ILogger logger, OperatorId @operator, string hash);

    [LoggerMessage(EventId = 2004, Level = LogLevel.Information, Message = "Order fill {Operator} {Hash} at {Price}; {Remaining} left")]
    public static partial void FillRecorded(this ILogger logger, OperatorId @operator, string hash, decimal price, int remaining);

    // Debug: the user's own record of the event is the row that failed to save, and shouting about bookkeeping in the
    // technical log would bury the trading it accompanies.
    [LoggerMessage(EventId = 2009, Level = LogLevel.Debug, Message = "Could not save an activity row for {Hash}; trading continues")]
    public static partial void HistoryNotSaved(this ILogger logger, string hash, Exception exception);

    // Named per item, because the venue-level message reads as "Steam is broken" when the truth is that one row is priced
    // where this market will not take it.
    [LoggerMessage(EventId = 2008, Level = LogLevel.Warning, Message = "Auto-bid skipped {Operator} {Hash} after it failed; other items continue")]
    public static partial void ItemFailed(this ILogger logger, OperatorId @operator, string hash, Exception exception);

    [LoggerMessage(EventId = 2005, Level = LogLevel.Warning, Message = "Auto-bid cycle failed for {Operator}")] public static partial void OperatorFailed(this ILogger logger, OperatorId @operator, Exception exception);

    [LoggerMessage(EventId = 2006, Level = LogLevel.Debug, Message = "Dry-run bid {Operator} {Hash} at {Price}")]
    public static partial void DryRunBid(this ILogger logger, OperatorId @operator, string hash, decimal price);

    [LoggerMessage(EventId = 2007, Level = LogLevel.Information, Message = "Cleared {Count} order(s) for {Operator}")]
    public static partial void OrdersCleared(this ILogger logger, OperatorId @operator, int count);
}