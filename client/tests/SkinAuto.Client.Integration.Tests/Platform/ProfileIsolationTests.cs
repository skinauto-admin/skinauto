using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Domain.Accounts;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using SkinAuto.Client.Infrastructure;
using SkinAuto.Client.Infrastructure.Accounts;
using SkinAuto.Client.Infrastructure.Persistence;

namespace SkinAuto.Client.Integration.Tests.Platform;

// The whole isolation story rests on the owner column being a profile and ProfileScope being scoped. An earlier
// version of this leaked because the scope was a singleton, so these pin the property rather than the plumbing.
public class ProfileIsolationTests
{
    private static OperatorRules TmRules => new(
        OperatorId.Tm, MinListingPrice: 0.5m, PriceTick: 0.01m, SupportsBuyOrders: true, SupportsSnipe: true,
        DefaultPollInterval: TimeSpan.FromSeconds(10), RequestSpacing: TimeSpan.FromMilliseconds(250));

    private string _dataDirectory = null!;
    private ServiceProvider _provider = null!;

    [SetUp]
    public async Task SetUp()
    {
        _dataDirectory = Path.Combine(Path.GetTempPath(), $"skinauto-profiles-{Guid.NewGuid():N}");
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
    public async Task TwoProfilesOnOneAccount_DoNotSeeEachOthersItems()
    {
        var first = await AddProfileAsync("First");
        var second = await AddProfileAsync("Second");

        await AddBuyItemAsync(first, "AK-47 | Redline (Field-Tested)");
        await AddBuyItemAsync(second, "M4A4 | Howl (Minimal Wear)");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await ItemNamesAsync(first), Is.EqualTo(["AK-47 | Redline (Field-Tested)"]));
            Assert.That(await ItemNamesAsync(second), Is.EqualTo(["M4A4 | Howl (Minimal Wear)"]));
        }
    }

    // Custody is the one that matters: two profiles are two Steam accounts, and one reading the other's authenticator
    // secret is the failure that makes the whole feature unshippable.
    [Test]
    public async Task TwoProfiles_KeepSeparateSteamSecrets()
    {
        var first = await AddProfileAsync("First");
        var second = await AddProfileAsync("Second");

        await SecretsAsync(first, store => store.SetAsync(SecretNames.SteamSharedSecret, "first-secret"));
        await SecretsAsync(second, store => store.SetAsync(SecretNames.SteamSharedSecret, "second-secret"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await SecretsAsync(first, store => store.GetAsync(SecretNames.SteamSharedSecret)), Is.EqualTo("first-secret"));
            Assert.That(await SecretsAsync(second, store => store.GetAsync(SecretNames.SteamSharedSecret)), Is.EqualTo("second-secret"));
        }
    }
    [Test]
    public async Task DeletingAProfile_TakesItsRowsWithIt()
    {
        var first = await AddProfileAsync("First");
        var second = await AddProfileAsync("Second");
        await AddBuyItemAsync(first, "AK-47 | Redline (Field-Tested)");
        await AddBuyItemAsync(second, "M4A4 | Howl (Minimal Wear)");

        using (var scope = _provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
            db.Profiles.Remove(await db.Profiles.SingleAsync(p => p.Id == first));
            await db.SaveChangesAsync();
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await ItemNamesAsync(first), Is.Empty);
            Assert.That(await ItemNamesAsync(second), Is.EqualTo(["M4A4 | Howl (Minimal Wear)"]));
        }
    }

    private async Task<Guid> AddProfileAsync(string name)
    {
        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
        var profile = Profile.Create(name, DateTimeOffset.UtcNow);
        db.Profiles.Add(profile);
        await db.SaveChangesAsync();
        return profile.Id;
    }

    private async Task AddBuyItemAsync(Guid profileId, string marketHashName)
    {
        using var scope = ScopeFor(profileId);
        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
        db.BuyItems.Add(BuyItem.Create(
            TmRules, "Cs2", null, marketHashName, null, null, Currency.Usd, 1m, 2m, true, false, 0.1m, 1, false, null));
        await db.SaveChangesAsync();
    }

    private async Task<string[]> ItemNamesAsync(Guid profileId)
    {
        using var scope = ScopeFor(profileId);
        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
        return await db.BuyItems.Select(i => i.MarketHashName).ToArrayAsync();
    }

    private async Task<T> SecretsAsync<T>(Guid profileId, Func<ISecretStore, Task<T>> use)
    {
        using var scope = ScopeFor(profileId);
        return await use(scope.ServiceProvider.GetRequiredService<ISecretStore>());
    }

    private async Task SecretsAsync(Guid profileId, Func<ISecretStore, Task> use)
    {
        using var scope = ScopeFor(profileId);
        await use(scope.ServiceProvider.GetRequiredService<ISecretStore>());
    }

    // What a profile runtime will do in phase 3: open a scope and say which profile it is for.
    private IServiceScope ScopeFor(Guid profileId)
    {
        var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ProfileScope>().SwitchTo(profileId);
        return scope;
    }
}