using SkinAuto.Client.Application.Updates;

namespace SkinAuto.Client.Application.Ports;

public interface IUpdateInstaller
{
    // Null when there is nothing newer, the app is not installed (dev run), or the check failed.
    Task<AvailableUpdate?> TryStageLatestAsync(CancellationToken cancellationToken = default);

    Task<bool> TryApplyAndRestartAsync(CancellationToken cancellationToken = default);

    void ApplyPendingOnExit();
}