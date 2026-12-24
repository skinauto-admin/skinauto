using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Selling.Queries;

internal static partial class GetSellMarketLog
{
    [LoggerMessage(EventId = 6274, Level = LogLevel.Warning, Message = "Sell market read failed for {Operator}; its rows show no prices or copies")]
    public static partial void SellMarketReadFailed(this ILogger logger, OperatorId @operator, Exception exception);
}