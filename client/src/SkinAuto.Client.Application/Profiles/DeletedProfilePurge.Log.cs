using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Application.Profiles;

internal static partial class DeletedProfilePurgeLog
{
    [LoggerMessage(EventId = 2310, Level = LogLevel.Information, Message = "Deleted profile {ProfileId} purged")]
    public static partial void Purged(this ILogger logger, Guid profileId);

    [LoggerMessage(EventId = 2311, Level = LogLevel.Warning, Message = "Deleted profile {ProfileId} still has trades the market could not take down; retrying later")]
    public static partial void PurgeDeferred(this ILogger logger, Guid profileId);
}