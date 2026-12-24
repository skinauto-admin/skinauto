using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using SkinAuto.Client.Infrastructure;
using SkinAuto.Client.Infrastructure.Accounts;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Platform;

// The rule lists are no longer polled every few seconds, so a write the engine makes - a fill using up a rule, a sale
// counting one down - reaches the screen only through the store announcing it.
public class ItemStoreNotificationTests
{
    private static readonly OperatorRules TmRules = new(
        OperatorId.Tm, MinListingPrice: 0.5m, PriceTick: 0.01m, SupportsBuyOrders: true, SupportsSnipe: true,
        DefaultPollInterval: TimeSpan.FromSeconds(10), RequestSpacing: TimeSpan.FromMilliseconds(250));

    private string _dataDirectory = null!;
    private ServiceProvider _provider = null!;
    private Mock<IUiNotifier> _notifier = null!;
    private Guid _profile;

    [SetUp]
    public void SetUp()
    {
        _dataDirectory = Path.Combine(Path.GetTempPath(), $"skinauto-tests-{Guid.NewGuid():N}");
        _notifier = new Mock<IUiNotifier>();
        var services = new ServiceCollection();
        services.AddClientInfrastructure(new ConfigurationBuilder().Build(), _dataDirectory);
        services.AddSingleton(_notifier.Object);
        _provider = services.BuildServiceProvider().WithViewedProfile();
        _profile = _provider.GetRequiredService<ActiveProfileStore>().Current!.Value;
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
    public async Task BuyItemStore_EveryWrite_NotifiesTheOwningProfile()
    {
        using var scope = _provider.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IBuyItemStore>();
        var item = Buy();

        await store.AddAsync(item);
        await store.UpdateAsync(item);
        await store.RemoveAsync(item.Id);
        await store.ReplaceAllAsync([Buy()]);
        await store.ClearAsync();

        _notifier.Verify(n => n.BuyItemsChanged(_profile), Times.Exactly(5));
    }

    [Test]
    public async Task SellItemStore_EveryWrite_NotifiesTheOwningProfile()
    {
        using var scope = _provider.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<ISellItemStore>();
        var item = Sell();

        await store.AddAsync(item);
        await store.UpdateAsync(item);
        await store.RemoveAsync(item.Id);
        await store.ReplaceAllAsync([Sell()]);
        await store.ClearAsync();

        _notifier.Verify(n => n.SellItemsChanged(_profile), Times.Exactly(5));
    }

    [Test]
    public async Task RemovingAMissingRule_DoesNotNotify()
    {
        using var scope = _provider.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IBuyItemStore>().RemoveAsync(Guid.NewGuid());
        await scope.ServiceProvider.GetRequiredService<ISellItemStore>().RemoveAsync(Guid.NewGuid());

        using (Assert.EnterMultipleScope())
        {
            _notifier.Verify(n => n.BuyItemsChanged(It.IsAny<Guid>()), Times.Never);
            _notifier.Verify(n => n.SellItemsChanged(It.IsAny<Guid>()), Times.Never);
        }
    }

    private static BuyItem Buy() =>
        BuyItem.Create(TmRules, "Cs2", "AK", "AK-47", null, null, Currency.Usd, 10m, 12m, true, false, 0.1m, 1, false, null);

    private static SellItem Sell() =>
        SellItem.Create(TmRules, "Cs2", "AK", "AK-47", null, null, Currency.Usd, 12m, 10m, true, false, 0.1m, 1);
}