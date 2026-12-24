namespace SkinAuto.Client.Shell.Features.Bot.SetDryRun;

public sealed record SetDryRunRequest
{
    public required bool Enabled { get; init; }
}