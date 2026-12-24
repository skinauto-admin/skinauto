namespace SkinAuto.Client.Infrastructure.Updates;

public sealed class UpdateOptions
{
    public const string SectionName = "Updates";

    // The public repo whose GitHub Releases carry the Velopack feed; empty turns self-update off.
    public string GitHubRepo { get; set; } = "";

    public bool Prerelease { get; set; }
}