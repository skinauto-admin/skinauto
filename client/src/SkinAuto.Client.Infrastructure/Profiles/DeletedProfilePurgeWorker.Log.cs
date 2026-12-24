using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Profiles;

internal static partial class DeletedProfilePurgeWorkerLog
{
    [LoggerMessage(EventId = 2312, Level = LogLevel.Warning, Message = "Purging deleted profiles failed; retrying next pass")]
    public static partial void PurgeFailed(this ILogger logger, Exception exception);
}