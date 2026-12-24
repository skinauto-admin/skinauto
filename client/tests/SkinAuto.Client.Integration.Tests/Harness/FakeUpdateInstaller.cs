using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Updates;

namespace SkinAuto.Client.Integration.Tests.Harness;

public sealed class FakeUpdateInstaller : IUpdateInstaller
{
    public int StageCalls { get; private set; }

    public int ApplyCalls { get; private set; }

    public int ApplyOnExitCalls { get; private set; }

    public bool Applies { get; set; } = true;

    public AvailableUpdate? Available { get; set; }

    public Task<AvailableUpdate?> TryStageLatestAsync(CancellationToken cancellationToken = default)
    {
        StageCalls++;
        return Task.FromResult(Available);
    }

    public Task<bool> TryApplyAndRestartAsync(CancellationToken cancellationToken = default)
    {
        ApplyCalls++;
        return Task.FromResult(Applies);
    }

    public void ApplyPendingOnExit() => ApplyOnExitCalls++;

    public void Reset()
    {
        StageCalls = 0;
        ApplyCalls = 0;
        ApplyOnExitCalls = 0;
        Applies = true;
        Available = null;
    }
}