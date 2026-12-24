using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Bot.Coordinators;

internal static partial class AccountCurrencySyncLog
{
    [LoggerMessage(EventId = 4001, Level = LogLevel.Information, Message = "Detected {Operator} account currency {Currency}")]
    public static partial void CurrencyDetected(this ILogger logger, OperatorId @operator, Currency currency);

    [LoggerMessage(EventId = 4002, Level = LogLevel.Warning, Message = "Could not detect the {Operator} account currency; its items stay untraded until the venue reports a wallet")]
    public static partial void DetectionFailed(this ILogger logger, OperatorId @operator, Exception exception);
}