namespace SkinAuto.Client.Application.Ports;

public interface IConfirmationSendPolicy
{
    bool CanToggle { get; }

    bool DryRun { get; }

    void SetDryRun(bool value);
}