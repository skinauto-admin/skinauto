using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Bot.Coordinators;

internal static partial class BuyCoordinatorLog
{
    [LoggerMessage(EventId = 1001, Level = LogLevel.Debug, Message = "Evaluating snipe {Operator} {Hash} at {Price}")]
    public static partial void Evaluating(this ILogger logger, OperatorId @operator, string hash, decimal price);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Information, Message = "Sniped {Operator} {Hash} at {Price}; {Remaining} left")]
    public static partial void Sniped(this ILogger logger, OperatorId @operator, string hash, decimal price, int remaining);

    [LoggerMessage(EventId = 1003, Level = LogLevel.Information, Message = "Dry-run snipe {Operator} {Hash} at {Price}; {Remaining} left")]
    public static partial void DryRunSnipe(this ILogger logger, OperatorId @operator, string hash, decimal price, int remaining);

    [LoggerMessage(EventId = 1004, Level = LogLevel.Warning, Message = "Buy failed for {Operator} {Hash} at {Price}: {Error}")]
    public static partial void BuyFailed(this ILogger logger, OperatorId @operator, string hash, decimal price, string? error);

    [LoggerMessage(EventId = 1005, Level = LogLevel.Debug, Message = "Skipping {Operator} {Hash}: currency mismatch (item {ItemCurrency}, account {AccountCurrency})")]
    public static partial void CurrencyMismatch(this ILogger logger, OperatorId @operator, string hash, Currency itemCurrency, Currency accountCurrency);

    [LoggerMessage(EventId = 1006, Level = LogLevel.Warning, Message = "Buy of {Operator} {Hash} at {Price} failed in flight; counted as unconfirmed until the venue settles it")]
    public static partial void BuyUnconfirmed(this ILogger logger, OperatorId @operator, string hash, decimal price, Exception exception);
}