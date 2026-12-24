using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Shell.Configuration;

internal static partial class FrontendApiLog
{
    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Information,
        Message = "FRONTEND {Method} {Path} -> {Status} in {ElapsedMs}ms\n  sent: {RequestBody}\n  got:  {ResponseBody}")]
    public static partial void FrontendExchange(
        this ILogger logger, string method, string path, int status, long elapsedMs, string requestBody, string responseBody);
}