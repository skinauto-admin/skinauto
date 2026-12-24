using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Startup;

internal static partial class StartupBootstrapperLog
{
    [LoggerMessage(EventId = 5101, Level = LogLevel.Information, Message = "[Restore] Startup restore finished; UI unblocked")]
    public static partial void Finished(this ILogger logger);

    [LoggerMessage(EventId = 5102, Level = LogLevel.Information, Message = "[Restore] Startup checks finished; the bot can start")]
    public static partial void ChecksFinished(this ILogger logger);

    [LoggerMessage(EventId = 5103, Level = LogLevel.Warning, Message = "[Restore] Startup checks failed; the bot can start, the ordinary passes retry them")]
    public static partial void ChecksFailed(this ILogger logger, Exception exception);
}