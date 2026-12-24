using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Platform;

public class PurchaseLogStoreTests
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";
    private static readonly ItemKey Key = new(OperatorId.Tm, Hash, "Cs2");
    private static readonly ItemKey SteamKey = new(OperatorId.Steam, Hash, "730");

    private string _dataDirectory = null!;
    private ServiceProvider _provider = null!;
    private Mock<IUiNotifier> _notifier = null!;

    [SetUp]
    public async Task SetUp()
    {
        _dataDirectory = Path.Combine(Path.GetTempPath(), $"skinauto-tests-{Guid.NewGuid():N}");
        _notifier = new Mock<IUiNotifier>();
        var services = new ServiceCollection();
        services.AddClientInfrastructure(new ConfigurationBuilder().Build(), _dataDirectory);
        services.AddSingleton(_notifier.Object);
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

    private async Task AddAsync(PurchaseLog log)
    {
        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IPurchaseLogStore>().AddAsync(log);
    }

    [Test]
    public async Task Purchase_NotifiesActivityBalanceAndBotStatus()
    {
        await AddAsync(PurchaseLog.CreateFill(Key, 10m, Currency.Usd, 123, DateTimeOffset.UtcNow));

        _notifier.Verify(n => n.ActivityChanged(), Times.Once);
        _notifier.Verify(n => n.BalanceChanged(), Times.Once);
        _notifier.Verify(n => n.BotStatusChanged(It.IsAny<Guid>()), Times.Once);
    }

    // Bot status carries the per-venue totals behind the Selling card, so a sale has to push it for the same reason a
    // buy does. Without this the sales figure sat still until the 30s poll while the buys beside it moved at once.
    [Test]
    public async Task Sale_NotifiesActivityBalanceAndBotStatus()
    {
        await AddAsync(PurchaseLog.CreateSold(Key, 12m, Currency.Usd, 123, DateTimeOffset.UtcNow));

        _notifier.Verify(n => n.ActivityChanged(), Times.Once);
        _notifier.Verify(n => n.BalanceChanged(), Times.Once);
        _notifier.Verify(n => n.BotStatusChanged(It.IsAny<Guid>()), Times.Once);
    }

    [Test]
    public async Task Failure_NotifiesActivityOnly()
    {
        await AddAsync(PurchaseLog.Create(Key, 0m, Currency.Usd, "custom", PurchaseStatus.Failed, DateTimeOffset.UtcNow));

        _notifier.Verify(n => n.ActivityChanged(), Times.Once);
        _notifier.Verify(n => n.BalanceChanged(), Times.Never);
        _notifier.Verify(n => n.BotStatusChanged(It.IsAny<Guid>()), Times.Never);
    }

    // The stat cards read this: a count and a money total per venue, never summed across them, because the wallets are
    // in different currencies and one figure over both would invent a rate.
    [Test]
    public async Task TotalsSince_SplitsBuysAndSalesPerVenue()
    {
        var now = DateTimeOffset.UtcNow;
        await AddAsync(PurchaseLog.Create(Key, 0.02m, Currency.Usd, "b1", PurchaseStatus.Purchased, now));
        await AddAsync(PurchaseLog.Create(Key, 0.03m, Currency.Usd, "b2", PurchaseStatus.Purchased, now));
        await AddAsync(PurchaseLog.Create(Key, 0.09m, Currency.Usd, "s1", PurchaseStatus.Sold, now));
        await AddAsync(PurchaseLog.Create(SteamKey, 4m, Currency.Usd, "s2", PurchaseStatus.Sold, now));

        using var scope = _provider.CreateScope();
        var totals = await scope.ServiceProvider.GetRequiredService<IPurchaseLogStore>()
            .TotalsSinceAsync(now.AddMinutes(-5));

        var tm = totals.Single(t => t.Operator == OperatorId.Tm);
        var steam = totals.Single(t => t.Operator == OperatorId.Steam);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(tm.Purchases, Is.EqualTo(2));
            Assert.That(tm.Spent, Is.EqualTo(0.05m));
            Assert.That(tm.Sales, Is.EqualTo(1));
            Assert.That(tm.Earned, Is.EqualTo(0.09m));
            Assert.That(steam.Purchases, Is.Zero);
            Assert.That(steam.Sales, Is.EqualTo(1));
            Assert.That(steam.Earned, Is.EqualTo(4m));
        }
    }

    // Yesterday's rows are not today's totals.
    [Test]
    public async Task TotalsSince_IgnoresAnythingBeforeTheCutoff()
    {
        var now = DateTimeOffset.UtcNow;
        await AddAsync(PurchaseLog.Create(Key, 5m, Currency.Usd, "old", PurchaseStatus.Sold, now.AddDays(-1)));

        using var scope = _provider.CreateScope();
        var totals = await scope.ServiceProvider.GetRequiredService<IPurchaseLogStore>()
            .TotalsSinceAsync(now.AddMinutes(-5));

        Assert.That(totals, Is.Empty);
    }

    [Test]
    public async Task FilteredEntry_WhenNotMainActivityAndVerboseOff_DoesNotNotify()
    {
        await AddAsync(PurchaseLog.CreateBid(Key, 9m, Currency.Usd, DateTimeOffset.UtcNow, dryRun: false));

        _notifier.Verify(n => n.ActivityChanged(), Times.Never);
        _notifier.Verify(n => n.BalanceChanged(), Times.Never);
    }
}