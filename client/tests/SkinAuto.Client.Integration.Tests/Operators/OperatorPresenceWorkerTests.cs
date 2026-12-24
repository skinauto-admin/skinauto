using Moq;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using SkinAuto.Client.Infrastructure.Operators;

namespace SkinAuto.Client.Integration.Tests.Operators;

public class OperatorPresenceWorkerTests
{
    private static BotStatus Status(bool buying, bool selling) => new(buying, selling, null);

    private static BuyItem Buy(string operatorRef) =>
        BuyItem.Create(TmRules, operatorRef, "AK", "AK-47", null, null, Currency.Usd, 10m, 12m, true, false, 0.1m, 1, false, null);

    private static SellItem Sell(string operatorRef) =>
        SellItem.Create(TmRules, operatorRef, "AK", "AK-47", null, null, Currency.Usd, 12m, 10m, true, false, 0.1m, 1);

    private static OperatorRules TmRules => new(
        OperatorId.Tm, MinListingPrice: 0.5m, PriceTick: 0.01m, SupportsBuyOrders: true, SupportsSnipe: true,
        DefaultPollInterval: TimeSpan.FromSeconds(10), RequestSpacing: TimeSpan.FromMilliseconds(250));

    private static IBuyItemStore BuyStore(params string[] games)
    {
        var store = new Mock<IBuyItemStore>();
        store.Setup(s => s.ListEnabledAsync(It.IsAny<CancellationToken>())).ReturnsAsync([.. games.Select(Buy)]);
        return store.Object;
    }

    private static ISellItemStore SellStore(params string[] games)
    {
        var store = new Mock<ISellItemStore>();
        store.Setup(s => s.ListEnabledAsync(It.IsAny<CancellationToken>())).ReturnsAsync([.. games.Select(Sell)]);
        return store.Object;
    }

    [Test]
    public async Task SellingOnly_BringsTheSellVenueOnline_EvenWithNoBuyItems()
    {
        var operators = await OperatorPresenceWorker.ActiveOperatorsAsync(
            Status(buying: false, selling: true), BuyStore(), SellStore("Cs2", "Dota2"), CancellationToken.None);

        Assert.That(operators, Is.EquivalentTo([OperatorId.Tm]));
    }

    [Test]
    public async Task BuyingOnly_DoesNotReadTheSellStore()
    {
        var sell = new Mock<ISellItemStore>();

        var operators = await OperatorPresenceWorker.ActiveOperatorsAsync(
            Status(buying: true, selling: false), BuyStore("Cs2"), sell.Object, CancellationToken.None);

        Assert.That(operators, Is.EquivalentTo([OperatorId.Tm]));
        sell.Verify(s => s.ListEnabledAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task BothActive_UnionsVenuesWithoutDuplicates()
    {
        var operators = await OperatorPresenceWorker.ActiveOperatorsAsync(
            Status(buying: true, selling: true), BuyStore("Cs2"), SellStore("Cs2", "Dota2"), CancellationToken.None);

        Assert.That(operators, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task NeitherActive_ReturnsEmpty()
    {
        var operators = await OperatorPresenceWorker.ActiveOperatorsAsync(
            Status(buying: false, selling: false), BuyStore("Cs2"), SellStore("Dota2"), CancellationToken.None);

        Assert.That(operators, Is.Empty);
    }

    [Test]
    public async Task ItemsPresentButExhausted_CountAsInactive()
    {
        var exhausted = Buy("Cs2");
        exhausted.RecordFill();
        var store = new Mock<IBuyItemStore>();
        store.Setup(s => s.ListEnabledAsync(It.IsAny<CancellationToken>())).ReturnsAsync([exhausted]);

        var operators = await OperatorPresenceWorker.ActiveOperatorsAsync(
            Status(buying: true, selling: false), store.Object, SellStore(), CancellationToken.None);

        Assert.That(operators, Is.Empty);
    }
}