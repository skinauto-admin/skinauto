using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Sending;

internal static partial class ReceiveCoordinatorLog
{
    [LoggerMessage(EventId = 6281, Level = LogLevel.Information, Message = "{Operator} accepted incoming offer {TradeOfferId} with {Items} item(s)")]
    public static partial void Received(this ILogger logger, OperatorId @operator, string tradeOfferId, int items);

    [LoggerMessage(EventId = 6282, Level = LogLevel.Warning, Message = "{Operator} offer {TradeOfferId} does not match its purchase or asks us to give {Giving} item(s); left for the user")]
    public static partial void NotSafeToAccept(this ILogger logger, OperatorId @operator, string tradeOfferId, int giving);

    [LoggerMessage(EventId = 6283, Level = LogLevel.Information, Message = "Dry run: {Operator} would accept incoming offer {TradeOfferId} with {Items} item(s)")]
    public static partial void WouldAccept(this ILogger logger, OperatorId @operator, string tradeOfferId, int items);

    [LoggerMessage(EventId = 6285, Level = LogLevel.Warning, Message = "{Operator} failed to receive purchase {Reference}")]
    public static partial void ReceiveFailed(this ILogger logger, OperatorId? @operator, string reference, Exception exception);
}