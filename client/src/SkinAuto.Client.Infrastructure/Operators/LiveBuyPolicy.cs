using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Infrastructure.Operators;

// The only buy policy in shipped (Release) builds: always live, no toggle. Debug builds use ToggleableBuyPolicy
// instead so the match loop can be exercised without spending money.
internal sealed class LiveBuyPolicy : IBuyExecutionPolicy
{
    public bool CanToggle => false;

    public bool DryRun => false;

    public void SetDryRun(bool value)
    {
    }
}