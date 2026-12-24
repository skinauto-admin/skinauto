using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

internal static partial class TmOperatorLog
{
    // Both of these exist because the card said "Needs attention" while the log file said nothing at all: readiness
    // turns a failure into a problem the UI can render, and returning it is not throwing, so nothing upstream logs it.
    [LoggerMessage(
        EventId = 5405,
        Level = LogLevel.Warning,
        Message = "market.csgo.com readiness check failed to reach the market; reporting the venue as unreachable")]
    public static partial void ReadinessUnreachable(this ILogger logger, Exception exception);

    [LoggerMessage(
        EventId = 5406,
        Level = LogLevel.Warning,
        Message = "market.csgo.com answered readiness but the account is not ready: {Problems}")]
    public static partial void NotReady(this ILogger logger, string problems);

    [LoggerMessage(
        EventId = 5407,
        Level = LogLevel.Warning,
        Message = "{Game} did not answer; its trades are skipped this pass and the other games go ahead")]
    public static partial void GameUnavailable(this ILogger logger, Game game, Exception exception);
}