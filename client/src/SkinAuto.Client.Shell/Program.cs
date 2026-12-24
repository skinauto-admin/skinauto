using SkinAuto.Client.Infrastructure.Realtime;
using SkinAuto.Client.Shell.Configuration;
using SkinAuto.Client.Shell.Endpoints;
using Velopack;

namespace SkinAuto.Client.Shell;

public static class Program
{
    private const string SingleInstanceMutexName = @"Local\SkinAuto.Client.SingleInstance";

    [STAThread]
    public static void Main(string[] args)
    {
        // Must run before anything else: handles Velopack install/update/uninstall hook args and exits early for them.
        VelopackApp.Build().Run();

        using var instanceLock = new Mutex(false, SingleInstanceMutexName);
        if (!TryAcquireSingleInstance(instanceLock))
        {
            return;
        }

        var builder = CreateAppBuilder(args);
        var app = builder.Build();
        ConfigurePipeline(app);

        app.MigrateClientDatabase();
        app.RunClientShell(windowClosed: instanceLock.ReleaseMutex);
    }

    public static WebApplicationBuilder CreateAppBuilder(string[] args, Action<IConfigurationManager>? configureConfiguration = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = Directory.GetCurrentDirectory(),
        });

        configureConfiguration?.Invoke(builder.Configuration);

        builder.Host.UseDefaultServiceProvider((_, options) =>
        {
            options.ValidateOnBuild = true;
            options.ValidateScopes = true;
        });

        builder.WebHost.UseUrls(builder.Environment.IsDevelopment() ? "http://127.0.0.1:5179" : "http://127.0.0.1:0");

        builder.AddClientFileLogging();

        builder.Services.AddClientShell(builder.Configuration);

        return builder;
    }

    public static void ConfigurePipeline(WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseCorsConfiguration();
        app.UseFrontendApiLogging();
        app.UseLocalApiSecret();
        app.UseRequestedProfile();
        app.UseClientSpa();
        app.MapEndpoints();
        app.MapClientRealtime();
#if DEBUG
        app.MapOpenApi();
#endif
    }

    private static bool TryAcquireSingleInstance(Mutex mutex)
    {
        try
        {
            if (mutex.WaitOne(TimeSpan.Zero))
            {
                return true;
            }

            // A running instance brings its own window forward. Otherwise the holder is exiting - an update relaunch
            // starts while the old process is still on its way out - so wait for it.
            return !InstanceActivation.TrySignalRunning() && mutex.WaitOne(TimeSpan.FromSeconds(10));
        }
        catch (AbandonedMutexException)
        {
            return true;
        }
    }
}