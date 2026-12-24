using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using SkinAuto.Client.Infrastructure;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Platform;

public class LocalDataResetTests
{
    private static OperatorRules TmRules => new(
        OperatorId.Tm, MinListingPrice: 0.5m, PriceTick: 0.01m, SupportsBuyOrders: true, SupportsSnipe: true,
        DefaultPollInterval: TimeSpan.FromSeconds(10), RequestSpacing: TimeSpan.FromMilliseconds(250));

    private string _dataDirectory = null!;
    private ServiceProvider _provider = null!;

    [SetUp]
    public async Task SetUp()
    {
        _dataDirectory = Path.Combine(Path.GetTempPath(), $"skinauto-reset-{Guid.NewGuid():N}");
        var services = new ServiceCollection();
        services.AddClientInfrastructure(new ConfigurationBuilder().Build(), _dataDirectory);
        _provider = services.BuildServiceProvider();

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
    public async Task ClearAsync_EmptiesEveryProfilesRows_AndGlobalSettings()
    {
        _provider.WithViewedProfile();

        using (var seedScope = _provider.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ClientDbContext>();
            db.BuyItems.Add(BuyItem.Create(TmRules, "Cs2", "buy", "AK-47", null, null, Currency.Usd, 1m, 2m, true, false, 0.1m, 1, false, null));
            await db.SaveChangesAsync();

            await seedScope.ServiceProvider.GetRequiredService<ISecretStore>().SetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot), "key");
            var settings = seedScope.ServiceProvider.GetRequiredService<ISettingsStore>();
            await settings.SaveAsync(await settings.GetAsync());
        }

        Assert.That(await CountAsync(db => db.BuyItems.IgnoreQueryFilters()), Is.EqualTo(1));
        Assert.That(await CountAsync(db => db.Settings), Is.EqualTo(1));

        using (var actScope = _provider.CreateScope())
        {
            await actScope.ServiceProvider.GetRequiredService<ILocalDataReset>().ClearAsync();
        }

        Assert.That(await CountAsync(db => db.BuyItems.IgnoreQueryFilters()), Is.EqualTo(0));
        Assert.That(await CountAsync(db => db.ProtectedSecrets.IgnoreQueryFilters()), Is.EqualTo(0));
        Assert.That(await CountAsync(db => db.Settings), Is.EqualTo(0));
    }

    private async Task<int> CountAsync(Func<ClientDbContext, IQueryable<object>> query)
    {
        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
        return await query(db).CountAsync();
    }
}