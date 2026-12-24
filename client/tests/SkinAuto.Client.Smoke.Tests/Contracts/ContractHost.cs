using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Application.Profiles.Commands;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Shell;

namespace SkinAuto.Client.Smoke.Contracts;

// The shipped composition, in process, with every hosted service taken out: the venue clients are exactly the ones the app
// builds (Refit settings, TmJson, rate limiters, resilience, the Steam session cookie), but nothing polls, pings or trades on
// its own. In process rather than through SmokeHost because the local API maps venue replies into view models, and a field
// that stopped deserialising there reads as an empty list - the contract has to be checked on the client the API sits on.
public sealed class ContractHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly string _dataDirectory;

    private ContractHost(WebApplication app, string dataDirectory, IServiceScope scope)
    {
        _app = app;
        _dataDirectory = dataDirectory;
        Scope = scope;
    }

    // Open on the restored profile: Steam custody is per profile, and the root scope would read nobody's session.
    public IServiceScope Scope { get; }

    public T Get<T>()
        where T : notnull => Scope.ServiceProvider.GetRequiredService<T>();

    public static async Task<ContractHost> StartAsync(byte[] backup, string passphrase, CancellationToken cancellationToken = default)
    {
        var dataDirectory = Path.Combine(Path.GetTempPath(), $"skinauto-contract-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dataDirectory);
        var builder = Program.CreateAppBuilder(
            [], config => config.AddInMemoryCollection(new Dictionary<string, string?> { ["DataDirectory"] = dataDirectory }));
        builder.Services.RemoveAll<IHostedService>();
        builder.Services.RemoveAll<IDesktopNotifier>();
        builder.Services.AddSingleton<IDesktopNotifier, NullDesktopNotifier>();
        var app = builder.Build();

        using (var setup = app.Services.CreateScope())
        {
            await setup.ServiceProvider.GetRequiredService<ClientDbInitializer>().InitializeAsync();
            await setup.ServiceProvider.GetRequiredService<EnsureViewedProfileHandler>().HandleAsync();
            await setup.ServiceProvider.GetRequiredService<IDeviceBackupService>().ImportAsync(backup, passphrase, cancellationToken);
        }

        var profile = app.Services.GetRequiredService<IViewedProfile>().Current
            ?? throw new InvalidOperationException("The backup restored no profile.");
        var scope = new ProfileScopeFactory(app.Services.GetRequiredService<IServiceScopeFactory>(), profile).CreateScope();

        // Every priced market.com read names the account's currency, and a restored backup may not carry one.
        var operators = scope.ServiceProvider.GetRequiredService<IOperatorRegistry>();
        await scope.ServiceProvider.GetRequiredService<AccountCurrencySync>().EnsureAsync(operators.Get(OperatorId.Tm), cancellationToken);

        return new ContractHost(app, dataDirectory, scope);
    }

    public async ValueTask DisposeAsync()
    {
        Scope.Dispose();
        await _app.DisposeAsync();
        SqliteConnection.ClearPool(new SqliteConnection($"Data Source={Path.Combine(_dataDirectory, "skinauto.db")}"));
        try
        {
            Directory.Delete(_dataDirectory, recursive: true);
        }
        catch (IOException)
        {
            // A pooled SQLite handle or the log file may still be held for a moment; the temp directory is not worth failing over.
        }
    }
}