using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Profiles;

internal static partial class ProfileRuntimesLog
{
    [LoggerMessage(EventId = 5901, Level = LogLevel.Warning, Message = "Profile {ProfileId} failed its pass.")]
    public static partial void ProfilePassFailed(this ILogger logger, Guid profileId, Exception exception);
}