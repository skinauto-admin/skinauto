using Microsoft.Extensions.Configuration;
using NReco.Logging.File;

namespace SkinAuto.Client.Shell.Configuration;

internal static class LoggingConfiguration
{
    private const int MaxLogFiles = 10;
    private const long FileSizeLimitBytes = 10 * 1024 * 1024;
    private const int MaxRollingFiles = 5;

    public static void AddClientFileLogging(this WebApplicationBuilder builder) =>
        builder.Logging.AddFile(PrepareLogFile(builder.Configuration), options =>
        {
            options.Append = true;
            options.FileSizeLimitBytes = FileSizeLimitBytes;
            options.MaxRollingFiles = MaxRollingFiles;
        });

    private static string PrepareLogFile(IConfiguration configuration)
    {
        var dir = ClientPaths.ResolveLogDirectory(configuration);
        Directory.CreateDirectory(dir);

        foreach (var stale in new DirectoryInfo(dir).GetFiles("skinauto-*.log")
            .OrderByDescending(f => f.CreationTimeUtc)
            .Skip(MaxLogFiles - 1))
        {
            try
            {
                stale.Delete();
            }
            catch (IOException)
            {
                // An older log still held open — leave it; it'll be pruned on a later launch.
            }
        }

        return Path.Combine(dir, $"skinauto-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.log");
    }
}