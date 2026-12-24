using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Http;

internal static partial class LoggingHttpMessageHandlerLog
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Debug, Message = "HTTP {Target} -> {Status} in {ElapsedMs}ms")]
    public static partial void Ok(this ILogger logger, string target, int status, long elapsedMs);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "HTTP {Target} -> {Status} in {ElapsedMs}ms; body: {Body}")]
    public static partial void Failure(this ILogger logger, string target, int status, long elapsedMs, string body);

    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "HTTP {Target} threw after {ElapsedMs}ms")]
    public static partial void Failed(this ILogger logger, string target, long elapsedMs, Exception exception);

    [LoggerMessage(
        EventId = 4,
        Level = LogLevel.Trace,
        Message = "HTTP {Target} -> {Status} in {ElapsedMs}ms\n  sent: {RequestBody}\n  got:  {ResponseBody}")]
    public static partial void Exchange(this ILogger logger, string target, int status, long elapsedMs, string requestBody, string responseBody);
}