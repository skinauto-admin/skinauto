using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Selling.Queries;

internal static partial class GetInventoryLog
{
    [LoggerMessage(
        EventId = 6271,
        Level = LogLevel.Information,
        Message = "Inventory read {Operator}: {Items} item(s) -> {Groups} group(s), {Locked} locked (refresh requested: {Refresh})")]
    public static partial void InventoryRead(this ILogger logger, OperatorId @operator, int items, int groups, int locked, bool refresh);

    [LoggerMessage(EventId = 6272, Level = LogLevel.Warning, Message = "Inventory read failed for {Operator}; its items are missing from the picker")]
    public static partial void InventoryReadFailed(this ILogger logger, OperatorId @operator, Exception exception);

    [LoggerMessage(EventId = 6273, Level = LogLevel.Warning, Message = "Inventory re-read failed for {Operator}; falling back to the venue's cached copy")]
    public static partial void InventoryRefreshFailed(this ILogger logger, OperatorId @operator, Exception exception);
}