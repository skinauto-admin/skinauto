using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Sending;

internal static partial class ConfirmationCoordinatorLog
{
    [LoggerMessage(
        EventId = 6211,
        Level = LogLevel.Information,
        Message = "Holding confirmation {CreatorId} for review: kind {Kind}, raw type {Type}, headline {Headline}")]
    public static partial void Held(this ILogger logger, string creatorId, ConfirmationKind kind, string type, string? headline);

    [LoggerMessage(EventId = 6212, Level = LogLevel.Information, Message = "Retiring {CreatorId}: Steam no longer lists its confirmation")]
    public static partial void Retired(this ILogger logger, string creatorId);

    [LoggerMessage(EventId = 6213, Level = LogLevel.Debug, Message = "Steam gave no confirmation list this cycle; nothing retired")]
    public static partial void ListUnavailable(this ILogger logger);

    [LoggerMessage(EventId = 6214, Level = LogLevel.Warning, Message = "Confirmation of {CreatorId} failed; holding for retry")]
    public static partial void ConfirmFailed(this ILogger logger, string creatorId, Exception exception);

    [LoggerMessage(
        EventId = 6215,
        Level = LogLevel.Warning,
        Message = "{Operator} could not report its expected trades; its trades will be held for review this cycle")]
    public static partial void ExpectedTradesUnavailable(this ILogger logger, OperatorId @operator, Exception exception);

    // The pair the whole engine turns on: a confirmation is auto-confirmed only when its creator_id is one of the trade
    // offer ids the venues reported. Logging both sides is what makes a non-match readable without a debugger.
    [LoggerMessage(
        EventId = 6216,
        Level = LogLevel.Information,
        Message = "Matching pending confirmations [{Pending}] against expected trades [{Expected}]")]
    public static partial void Matching(this ILogger logger, string pending, string expected);

    [LoggerMessage(
        EventId = 6217,
        Level = LogLevel.Debug,
        Message = "Confirmation {CreatorId} (type {Type}) is unmatched but the bot may still claim it; re-judging next cycle")]
    public static partial void MayStillBeOwn(this ILogger logger, string creatorId, string type);

    [LoggerMessage(
        EventId = 6218,
        Level = LogLevel.Debug,
        Message = "Confirmation {CreatorId} is a delivery this app sent; leaving it to the delivery pass")]
    public static partial void LeftForDelivery(this ILogger logger, string creatorId);
}