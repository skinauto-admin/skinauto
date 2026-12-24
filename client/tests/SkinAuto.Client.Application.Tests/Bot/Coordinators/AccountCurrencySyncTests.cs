using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Tests.Bot.Coordinators;

public class AccountCurrencySyncTests
{
    [Test]
    public async Task EnsureAsync_ColdCache_AsksTheVenue_AndPersistsOntoItsConfig()
    {
        var cache = NewCache();
        var store = ConfigStore();
        var venue = Venue("eur");

        var result = await Sync(venue, store, cache).EnsureAsync(venue.Object);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(Currency.Eur));
            Assert.That(cache.Get(OperatorId.Tm), Is.EqualTo(Currency.Eur));
            store.Verify(s => s.SaveAsync(It.Is<OperatorConfig>(c => c.Currency == Currency.Eur), It.IsAny<CancellationToken>()), Times.Once);
            Assert.That(await store.Object.FindAsync(), Is.Not.Null);
        }
    }

    [Test]
    public async Task EnsureAsync_WarmCache_ReturnsCached_WithoutAskingTheVenue()
    {
        var cache = NewCache();
        cache.Set(OperatorId.Tm, Currency.Usd);
        var venue = Venue("eur");

        var result = await Sync(venue, ConfigStore(), cache).EnsureAsync(venue.Object);

        Assert.That(result, Is.EqualTo(Currency.Usd));
        venue.Verify(m => m.GetBalanceAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task EnsureAsync_CachesEachVenueSeparately()
    {
        var tm = Venue("eur");
        var steam = Venue("rub", OperatorId.Steam);
        var sync = Sync(ConfigStore(), NewCache(), tm.Object, steam.Object);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await sync.EnsureAsync(tm.Object), Is.EqualTo(Currency.Eur));
            Assert.That(await sync.EnsureAsync(steam.Object), Is.EqualTo(Currency.Rub));
        }
    }

    [Test]
    public async Task EnsureAsync_VenueWithoutAWallet_ReturnsNull()
    {
        var venue = new Mock<IWalletlessOperator>();
        venue.SetupGet(o => o.Id).Returns(OperatorId.Tm);
        venue.SetupGet(o => o.Rules).Returns(TestOperator.Rules());

        var sync = Sync(ConfigStore(), NewCache(), venue.Object);

        Assert.That(await sync.EnsureAsync(venue.Object), Is.Null);
    }

    [Test]
    public async Task EnsureAsync_VenueThrows_ReturnsNull()
    {
        var venue = TestOperator.Create();
        venue.Setup(m => m.GetBalanceAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException());

        Assert.That(await Sync(venue, ConfigStore(), NewCache()).EnsureAsync(venue.Object), Is.Null);
    }

    // An unreadable code used to become "usd", mislabelling the UI and mispricing every row by the exchange rate.
    [Test]
    public async Task EnsureAsync_CurrencyWeCannotRead_ReturnsNull_AndPersistsNothing()
    {
        var store = ConfigStore();
        var venue = Venue("dollars");

        var result = await Sync(venue, store, NewCache()).EnsureAsync(venue.Object);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.Null);
            store.Verify(s => s.SaveAsync(It.IsAny<OperatorConfig>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    [Test]
    public async Task EnsureAllAsync_DetectsForEveryRegisteredVenue()
    {
        var tm = Venue("eur");
        var steam = Venue("rub", OperatorId.Steam);

        await Sync(ConfigStore(), NewCache(), tm.Object, steam.Object).EnsureAllAsync();

        using (Assert.EnterMultipleScope())
        {
            tm.Verify(m => m.GetBalanceAsync(It.IsAny<CancellationToken>()), Times.Once);
            steam.Verify(m => m.GetBalanceAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
    }

    [Test]
    public async Task ClearCache_ForcesReDetection()
    {
        var cache = NewCache();
        cache.Set(OperatorId.Tm, Currency.Usd);
        var venue = Venue("eur");
        var sync = Sync(venue, ConfigStore(), cache);

        sync.ClearCache();
        var result = await sync.EnsureAsync(venue.Object);

        Assert.That(result, Is.EqualTo(Currency.Eur));
        venue.Verify(m => m.GetBalanceAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // Session start sweeps every venue. A venue the user has switched off must not be swept: the read costs a request
    // on a rate-limited endpoint and a paused venue prices nothing.
    [Test]
    public async Task EnsureAll_SkipsADisabledVenue()
    {
        var venue = Venue("usd");
        var store = ConfigStore();
        var disabled = OperatorConfig.ForVenue(venue.Object.Rules);
        disabled.Disable();
        await store.Object.SaveAsync(disabled);

        await Sync(venue, store, NewCache()).EnsureAllAsync();

        venue.Verify(m => m.GetBalanceAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static AccountCurrencyCache NewCache() => new(TimeProvider.System);

    private static Mock<ITestOperator> Venue(string currencyCode, OperatorId id = OperatorId.Tm)
    {
        var venue = TestOperator.Create(id);
        venue.Setup(m => m.GetBalanceAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new OperatorBalance(100m, currencyCode));
        return venue;
    }

    private static AccountCurrencySync Sync(Mock<ITestOperator> venue, Mock<IOperatorConfigStore> store, AccountCurrencyCache cache) =>
        Sync(store, cache, venue.Object);

    private static AccountCurrencySync Sync(Mock<IOperatorConfigStore> store, AccountCurrencyCache cache, params IOperator[] operators) =>
        new(TestOperator.Registry(operators), new OperatorConfigs([store.Object, ConfigStore(OperatorId.Steam).Object]), cache, NullLogger<AccountCurrencySync>.Instance);

    // Stateful and one per venue: a seeded config has to be found on the next read, and a venue with no store of its own
    // has nowhere to keep settings at all.
    private static Mock<IOperatorConfigStore> ConfigStore(OperatorId venue = OperatorId.Tm)
    {
        OperatorConfig? saved = null;
        var store = new Mock<IOperatorConfigStore>();
        store.SetupGet(s => s.Operator).Returns(venue);
        store.Setup(s => s.FindAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => saved);
        store.Setup(s => s.SaveAsync(It.IsAny<OperatorConfig>(), It.IsAny<CancellationToken>()))
            .Callback((OperatorConfig c, CancellationToken _) => saved = c);
        return store;
    }
}