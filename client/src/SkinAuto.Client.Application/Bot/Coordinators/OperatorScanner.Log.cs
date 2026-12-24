using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Application.Bot.Coordinators;

internal static partial class OperatorScannerLog
{
    [LoggerMessage(EventId = 3001, Level = LogLevel.Debug, Message = "Scanning {Count} snipe-enabled item(s)")]
    public static partial void ScanStart(this ILogger logger, int count);

    [LoggerMessage(EventId = 3002, Level = LogLevel.Warning, Message = "Scan failed for {Hash}")]
    public static partial void ItemFailed(this ILogger logger, string hash, Exception exception);
}