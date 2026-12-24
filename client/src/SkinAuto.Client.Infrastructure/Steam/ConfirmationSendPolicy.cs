using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Infrastructure.Steam;

// The only confirmation policy in shipped (Release) builds: always live, no toggle. Debug builds use
// ToggleableConfirmationPolicy instead so the verify/confirm loop runs without live-confirming a real trade.
internal sealed class LiveConfirmationPolicy : IConfirmationSendPolicy
{
    public bool CanToggle => false;

    public bool DryRun => false;

    public void SetDryRun(bool value) { }
}

// Debug-only. Defaults dry-run ON (confirm-nothing, log-only) so dev/tests never approve a real Steam trade.
internal sealed class ToggleableConfirmationPolicy : IConfirmationSendPolicy
{
    private volatile bool _dryRun = true;

    public bool CanToggle => true;

    public bool DryRun => _dryRun;

    public void SetDryRun(bool value) => _dryRun = value;
}