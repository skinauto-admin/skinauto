using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Updates;

internal static partial class VelopackUpdateInstallerLog
{
    [LoggerMessage(EventId = 5501, Level = LogLevel.Warning, Message = "Downloaded update {Version} — it will install when the user closes the app")]
    public static partial void StagingUpdate(this ILogger logger, string version);

    [LoggerMessage(EventId = 5503, Level = LogLevel.Warning, Message = "Applying update {Version} — the app will now exit and relaunch")]
    public static partial void ApplyingUpdate(this ILogger logger, string version);

    [LoggerMessage(EventId = 5504, Level = LogLevel.Warning, Message = "Installing update {Version} on exit (no relaunch)")]
    public static partial void ApplyingOnExit(this ILogger logger, string version);

    [LoggerMessage(EventId = 5502, Level = LogLevel.Warning, Message = "Update staging failed; staying on the current version")]
    public static partial void UpdateApplyFailed(this ILogger logger, Exception exception);
}