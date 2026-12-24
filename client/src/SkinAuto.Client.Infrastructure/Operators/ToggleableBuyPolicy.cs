using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Infrastructure.Operators;

internal sealed class ToggleableBuyPolicy : IBuyExecutionPolicy
{
    private volatile bool _dryRun;

    public bool CanToggle => true;

    public bool DryRun => _dryRun;

    public void SetDryRun(bool value) => _dryRun = value;
}