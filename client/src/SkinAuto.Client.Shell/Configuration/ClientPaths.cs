using Microsoft.Extensions.Configuration;

namespace SkinAuto.Client.Shell.Configuration;

internal static class ClientPaths
{
    private const string AppFolder = "SkinAuto";

    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        AppFolder);

    public static string LogDirectory { get; } = Path.Combine(DataDirectory, "logs");

    public static string ResolveDataDirectory(IConfiguration configuration) =>
        configuration["DataDirectory"] is { Length: > 0 } overridden ? overridden : DataDirectory;

    public static string ResolveLogDirectory(IConfiguration configuration) =>
        Path.Combine(ResolveDataDirectory(configuration), "logs");
}