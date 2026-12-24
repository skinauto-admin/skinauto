namespace SkinAuto.Client.Application.Ports;

// Gates whether a matched item is actually bought. In shipped builds the only implementation is live-only
// (CanToggle=false, DryRun=false) — there is no dry-run switch to decompile. Dev builds swap in a toggleable
// implementation so the match loop can be exercised without spending money.
public interface IBuyExecutionPolicy
{
    bool CanToggle { get; }

    bool DryRun { get; }

    void SetDryRun(bool value);
}