using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

internal static partial class SteamOperatorLog
{
    // Debug, not warning: a missing thumbnail costs the user nothing, and a watch list of items Steam has never described
    // would otherwise fill the log with noise on every poll.
    [LoggerMessage(
        EventId = 5601,
        Level = LogLevel.Debug,
        Message = "Could not learn an icon for '{MarketHashName}'; the row renders without a picture")]
    public static partial void IconUnavailable(this ILogger logger, string marketHashName, Exception exception);
}