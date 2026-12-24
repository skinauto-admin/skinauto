using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Custody;
using SkinAuto.Client.Infrastructure;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Infrastructure.Steam;
using SkinAuto.Client.Infrastructure.Steam.Auth;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Steam;

// Shared fixture: real DI graph + SQLite, with SteamAuthClient's transport swapped for FakeSteamApiHandler.
// Mirrors SteamTokenProviderTests' approach (fresh provider, overridden primary handler).
public abstract class SteamTestBase
{
    private string _dataDirectory = null!;
    private ServiceProvider _provider = null!;

    protected FakeSteamApiHandler Steam { get; private set; } = null!;

    protected FakeSteamCommunityHandler Community { get; private set; } = null!;

    [SetUp]
    public async Task SetUp()
    {
        _dataDirectory = Path.Combine(Path.GetTempPath(), $"skinauto-steam-{Guid.NewGuid():N}");
        Steam = new FakeSteamApiHandler();
        Community = new FakeSteamCommunityHandler();
        var services = new ServiceCollection();
        services.AddClientInfrastructure(new ConfigurationBuilder().Build(), _dataDirectory);
        services.AddSingleton(Mock.Of<IUiNotifier>());
        services.AddHttpClient<SteamAuthClient>().ConfigurePrimaryHttpMessageHandler(() => Steam);
        services.AddHttpClient<SteamCommunityClient>().ConfigurePrimaryHttpMessageHandler(() => Community);
        services.AddHttpClient<SteamWebApiClient>().ConfigurePrimaryHttpMessageHandler(() => Steam);
        _provider = services.BuildServiceProvider().WithViewedProfile();

        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ClientDbInitializer>().InitializeAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _provider.DisposeAsync();
        Steam.Dispose();
        Community.Dispose();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dataDirectory))
        {
            Directory.Delete(_dataDirectory, recursive: true);
        }
    }

    protected ISteamAuthenticator Authenticator => _provider.GetRequiredService<ISteamAuthenticator>();

    protected ISteamSessionManager Session => _provider.GetRequiredService<ISteamSessionManager>();

    protected IServiceScope NewScope() => _provider.CreateScope();

    protected async Task<string?> SecretAsync(string name)
    {
        using var scope = _provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISecretStore>().GetAsync(name);
    }

    protected async Task StoreSecretAsync(string name, string value)
    {
        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISecretStore>().SetAsync(name, value);
    }

    protected async Task SeedAuthenticatorRowAsync(bool backupsAcknowledged = true)
    {
        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
        db.SteamAuthenticators.Add(SteamAuthenticator.Link(Steam.SteamId, backupsAcknowledged, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
    }
}