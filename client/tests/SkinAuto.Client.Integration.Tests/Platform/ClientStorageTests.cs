using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Platform;

public class ClientStorageTests
{
    private string _dataDirectory = null!;
    private ServiceProvider _provider = null!;

    [SetUp]
    public async Task SetUp()
    {
        _dataDirectory = Path.Combine(Path.GetTempPath(), $"skinauto-tests-{Guid.NewGuid():N}");
        var services = new ServiceCollection();
        services.AddClientInfrastructure(new ConfigurationBuilder().Build(), _dataDirectory);
        services.AddClientApplication();
        _provider = services.BuildServiceProvider().WithViewedProfile();

        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ClientDbInitializer>().InitializeAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _provider.DisposeAsync();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dataDirectory))
        {
            Directory.Delete(_dataDirectory, recursive: true);
        }
    }

    [Test]
    public async Task Settings_FirstRead_CreatesDefaults()
    {
        using var scope = _provider.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<ISettingsStore>();

        var settings = await store.GetAsync();

        Assert.That(settings.Language, Is.EqualTo("en"));
        Assert.That(settings.NotificationsEnabled, Is.True);
    }

    [Test]
    public async Task OperatorConfig_FirstRead_SeedsFromTheVenuesOwnDefaults()
    {
        using var scope = _provider.CreateScope();

        var config = await ConfigAsync(scope.ServiceProvider);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(config.Enabled, Is.True);
            Assert.That(config.Currency, Is.Null);
            Assert.That(config.PollInterval, Is.EqualTo(TimeSpan.FromSeconds(10)));
        }
    }

    [Test]
    public async Task OperatorConfig_Save_PersistsAcrossScopes()
    {
        using (var writeScope = _provider.CreateScope())
        {
            var configs = writeScope.ServiceProvider.GetRequiredService<OperatorConfigs>();
            var config = await ConfigAsync(writeScope.ServiceProvider);
            config.DetectCurrency(Currency.FromCode("uah"));
            config.PollEvery(TimeSpan.FromSeconds(30));
            config.Disable();
            await configs.SaveAsync(config);
        }

        using var readScope = _provider.CreateScope();
        var reloaded = await ConfigAsync(readScope.ServiceProvider);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reloaded.Currency, Is.EqualTo(Currency.FromCode("uah")));
            Assert.That(reloaded.PollInterval, Is.EqualTo(TimeSpan.FromSeconds(30)));
            Assert.That(reloaded.Enabled, Is.False);
        }
    }

    [Test]
    public async Task Settings_Save_PersistsAcrossScopes()
    {
        using (var writeScope = _provider.CreateScope())
        {
            var store = writeScope.ServiceProvider.GetRequiredService<ISettingsStore>();
            var settings = await store.GetAsync();
            settings.Update(
                "de", verboseActivity: true, activityCollapsed: true, notificationsEnabled: false, keepRunningOnClose: false);
            await store.SaveAsync(settings);
        }

        using var readScope = _provider.CreateScope();
        var reloaded = await readScope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync();

        Assert.That(reloaded.Language, Is.EqualTo("de"));
        Assert.That(reloaded.NotificationsEnabled, Is.False);
        Assert.That(reloaded.VerboseActivity, Is.True);
        Assert.That(reloaded.ActivityCollapsed, Is.True);
    }

    [Test]
    public async Task SecretStore_SetThenGet_RoundTrips()
    {
        using var scope = _provider.CreateScope();
        var secrets = scope.ServiceProvider.GetRequiredService<ISecretStore>();

        await secrets.SetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot), "market-secret-key");

        Assert.That(await secrets.GetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot)), Is.EqualTo("market-secret-key"));
        Assert.That(await secrets.ContainsAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot)), Is.True);
    }

    [Test]
    public async Task SecretStore_Set_OverwritesExisting()
    {
        using var scope = _provider.CreateScope();
        var secrets = scope.ServiceProvider.GetRequiredService<ISecretStore>();

        await secrets.SetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot), "first");
        await secrets.SetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot), "second");

        Assert.That(await secrets.GetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot)), Is.EqualTo("second"));
    }

    [Test]
    public async Task SecretStore_Remove_DeletesSecret()
    {
        using var scope = _provider.CreateScope();
        var secrets = scope.ServiceProvider.GetRequiredService<ISecretStore>();
        await secrets.SetAsync(SecretNames.SteamRevocationCode, "token");

        await secrets.RemoveAsync(SecretNames.SteamRevocationCode);

        Assert.That(await secrets.GetAsync(SecretNames.SteamRevocationCode), Is.Null);
        Assert.That(await secrets.ContainsAsync(SecretNames.SteamRevocationCode), Is.False);
    }

    [Test]
    public async Task SecretStore_GetMissing_ReturnsNull()
    {
        using var scope = _provider.CreateScope();
        var secrets = scope.ServiceProvider.GetRequiredService<ISecretStore>();

        Assert.That(await secrets.GetAsync("absent"), Is.Null);
    }

    private static Task<OperatorConfig> ConfigAsync(IServiceProvider services) =>
        services.GetRequiredService<OperatorConfigs>()
            .ForAsync(services.GetRequiredService<IOperatorRegistry>().Get(OperatorId.Tm));
}