using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SkinAuto.Client.Application.Bot.Books;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Tests.Bot.Coordinators;

public class AutoBidCoordinatorTests
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";

    private static readonly ItemRef Ref = new(Hash, null, TestOperator.SubVenue);

    private static readonly ItemKey Key = ItemKey.For(OperatorId.Tm, Ref);

    [Test]
    public async Task NoCompetitor_PlacesOrderAtBasePrice()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m);
        var venue = Venue();
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.PlaceOrderAsync(Ref, 10m, 1, It.IsAny<CancellationToken>()), Times.Once);
    }

    // Each venue is polled at its own interval rather than at the fastest venue's, which the workers tick at.
    [Test]
    public async Task ItemNotYetDueAnotherQuote_IsLeftAlone()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m);
        var venue = Venue();
        var schedule = new ItemRefreshSchedule(TimeProvider.System);
        schedule.MarkQuoted(RefreshPurpose.Bid, Key);
        var coordinator = Coordinator(Store(item), TestOperator.Registry(venue.Object), Mock.Of<IPurchaseLogStore>(), dryRun: false, schedule: schedule);

        await coordinator.RunAsync();

        using (Assert.EnterMultipleScope())
        {
            venue.Verify(m => m.GetBookAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>()), Times.Never);
            venue.Verify(m => m.PlaceOrderAsync(It.IsAny<ItemRef>(), It.IsAny<decimal>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    // The gate sits after the stale-order sweep on purpose: narrowing that sweep would read a merely not-due item as one
    // the user had stopped wanting, and cancel the resting order it is holding.
    [Test]
    public async Task ItemNotYetDueAnotherQuote_KeepsItsRestingOrder()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m);
        var venue = Venue(activeOrders: new Dictionary<string, decimal> { [Hash] = 10m });
        var schedule = new ItemRefreshSchedule(TimeProvider.System);
        schedule.MarkQuoted(RefreshPurpose.Bid, Key);
        var coordinator = Coordinator(Store(item), TestOperator.Registry(venue.Object), Mock.Of<IPurchaseLogStore>(), dryRun: false, schedule: schedule);

        await coordinator.RunAsync();

        venue.Verify(m => m.CancelOrderAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Outbid_RaisesToCompetitorPlusStep_CappedAtMax()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m);
        var venue = Venue(bestBids: new Dictionary<string, decimal> { [Hash] = 11m });
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.PlaceOrderAsync(Ref, 11.1m, 1, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Outbid_SkipsUnaffordableTopBid_OutbidsHighestReachable()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m);
        var venue = Venue(bidLadders: new Dictionary<string, IReadOnlyList<BookLevel>>
        {
            [Hash] = [new BookLevel(15m, 1), new BookLevel(11m, 1)]
        });
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.PlaceOrderAsync(Ref, 11.1m, 1, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Outbid_NeverExceedsCeiling()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 5m);
        var venue = Venue(bestBids: new Dictionary<string, decimal> { [Hash] = 11m });
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.PlaceOrderAsync(Ref, 12m, 1, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task OrderAlreadyAtTarget_DoesNotResend()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m);
        var venue = Venue(activeOrders: new Dictionary<string, decimal> { [Hash] = 10m });
        var ledger = new LiveOrderBook();
        ledger.Set(Key, 10m, 1);
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, ledger);

        await coordinator.RunAsync();

        venue.Verify(m => m.PlaceOrderAsync(It.IsAny<ItemRef>(), It.IsAny<decimal>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task UntrackedExistingOrder_IsReissuedFresh()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m, quantity: 2);
        var venue = Venue(activeOrders: new Dictionary<string, decimal> { [Hash] = 10m });
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.PlaceOrderAsync(Ref, 10m, 2, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Fill_LogsAndCountsDownAndDeactivates()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m, quantity: 1);
        var venue = Venue(fills: [Fill(555, 9m, item.ActiveSince.AddMinutes(1))]);
        var purchases = new Mock<IPurchaseLogStore>();
        purchases.Setup(p => p.HasFillAsync(OperatorId.Tm, 555, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var store = Store(item);
        var coordinator = Coordinator(store, venue, purchases.Object, dryRun: false);

        await coordinator.RunAsync();

        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.MarketItemId == 555 && l.Status == PurchaseStatus.Purchased), It.IsAny<CancellationToken>()), Times.Once);
        store.Verify(s => s.UpdateAsync(item, It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(item.Quantity, Is.EqualTo(0));
        Assert.That(item.IsActive, Is.False);
    }

    [Test]
    public async Task Fill_AwaitingManualAcceptance_RaisesADesktopNotification()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m, quantity: 1);
        var venue = Venue(fills: [Fill(557, 9m, item.ActiveSince.AddMinutes(1))]);
        var purchases = new Mock<IPurchaseLogStore>();
        purchases.Setup(p => p.HasFillAsync(OperatorId.Tm, 557, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var notifier = new Mock<IDesktopNotifier>();
        var coordinator = Coordinator(Store(item), venue, purchases.Object, dryRun: false, notifier: notifier.Object);

        await coordinator.RunAsync();

        notifier.Verify(n => n.Notify(It.Is<string>(t => t.StartsWith("Item bought")), It.Is<string>(b => b.Contains(Hash))), Times.Once);
    }

    [Test]
    public async Task Fill_PartialQuantity_KeepsOrderLive()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m, quantity: 3);
        var venue = Venue(
            activeOrders: new Dictionary<string, decimal> { [Hash] = 10m },
            fills: [Fill(556, 9m, item.ActiveSince.AddMinutes(1))]);
        var purchases = new Mock<IPurchaseLogStore>();
        purchases.Setup(p => p.HasFillAsync(OperatorId.Tm, 556, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var coordinator = Coordinator(Store(item), venue, purchases.Object, dryRun: false);

        await coordinator.RunAsync();

        Assert.That(item.Quantity, Is.EqualTo(2));
        Assert.That(item.IsActive, Is.True);
        venue.Verify(m => m.CancelOrderAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Fill_OlderThanActiveSince_IsIgnored()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m, quantity: 1);
        var venue = Venue(fills: [Fill(999, 9m, item.ActiveSince.AddMinutes(-1))]);
        var purchases = new Mock<IPurchaseLogStore>();
        var coordinator = Coordinator(Store(item), venue, purchases.Object, dryRun: false);

        await coordinator.RunAsync();

        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.Status == PurchaseStatus.Purchased), It.IsAny<CancellationToken>()), Times.Never);
        Assert.That(item.Enabled, Is.True);
    }

    [Test]
    public async Task Fill_FromAnotherSubVenue_IsNotMatched()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m, quantity: 1);
        var venue = Venue(fills: [Fill(444, 9m, item.ActiveSince.AddMinutes(1)) with { OperatorRef = TestOperator.OtherSubVenue }]);
        var purchases = new Mock<IPurchaseLogStore>();
        var coordinator = Coordinator(Store(item), venue, purchases.Object, dryRun: false);

        await coordinator.RunAsync();

        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.MarketItemId == 444), It.IsAny<CancellationToken>()), Times.Never);
        Assert.That(item.Quantity, Is.EqualTo(1));
    }

    [Test]
    public async Task DryRun_PlacesNoRealOrders_ButLogsIntendedBid()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m);
        var venue = Venue(bestBids: new Dictionary<string, decimal> { [Hash] = 11m });
        var purchases = new Mock<IPurchaseLogStore>();
        var coordinator = Coordinator(Store(item), venue, purchases.Object, dryRun: true);

        await coordinator.RunAsync();

        venue.Verify(m => m.PlaceOrderAsync(It.IsAny<ItemRef>(), It.IsAny<decimal>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.Status == PurchaseStatus.DryRunBid && l.Price == 11.1m), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task MismatchedCurrency_ItemIsSkipped()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m, currency: Currency.Rub);
        var venue = Venue();
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.PlaceOrderAsync(It.IsAny<ItemRef>(), It.IsAny<decimal>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task LiveBid_LogsBidActivity()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m);
        var venue = Venue(bestBids: new Dictionary<string, decimal> { [Hash] = 11m });
        var purchases = new Mock<IPurchaseLogStore>();
        var coordinator = Coordinator(Store(item), venue, purchases.Object, dryRun: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.PlaceOrderAsync(Ref, 11.1m, 1, It.IsAny<CancellationToken>()), Times.Once);
        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.Status == PurchaseStatus.Bid && l.Price == 11.1m), It.IsAny<CancellationToken>()), Times.Once);
    }

    // The best bid in the book is our own order. Stepping above it would be bidding against ourselves; leaving it at 11
    // would keep paying a point over base with nobody competing. It comes back to base instead.
    [Test]
    public async Task OwnStandingOrder_NotBeaten_ReturnsToBaseRatherThanOutbiddingItself()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m);
        var venue = Venue(
            bestBids: new Dictionary<string, decimal> { [Hash] = 11m },
            activeOrders: new Dictionary<string, decimal> { [Hash] = 11m });
        var ledger = new LiveOrderBook();
        ledger.Set(Key, 11m, 1);
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, ledger);

        await coordinator.RunAsync();

        venue.Verify(m => m.PlaceOrderAsync(Ref, 10m, 1, It.IsAny<CancellationToken>()), Times.Once);
        venue.Verify(m => m.PlaceOrderAsync(Ref, 11.1m, It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task DuplicateItemsSameHash_OnlyOldestWinnerPlacesOrderWithItsOwnQuantity()
    {
        var first = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m, quantity: 2);
        var second = Item(basePrice: 10m, maxPrice: 14m, capped: true, step: 0.1m, quantity: 3);
        var venue = Venue();
        var coordinator = Coordinator(Store(first, second), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.PlaceOrderAsync(Ref, 10m, 2, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task QuantityEditedWhilePriceHeld_ReissuesOrderWithNewCount()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m, quantity: 2);
        var venue = Venue(activeOrders: new Dictionary<string, decimal> { [Hash] = 10m });
        var ledger = new LiveOrderBook();
        ledger.Set(Key, 10m, 5);
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, ledger);

        await coordinator.RunAsync();

        venue.Verify(m => m.CancelOrderAsync(Ref, It.IsAny<CancellationToken>()), Times.Once);
        venue.Verify(m => m.PlaceOrderAsync(Ref, 10m, 2, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task DisabledItemOrder_RemovedFromLedgerEvenWhenGetOrdersEmpty()
    {
        var venue = Venue();
        var ledger = new LiveOrderBook();
        ledger.Set(Key, 10m, 1);
        var purchases = new Mock<IPurchaseLogStore>();
        var coordinator = Coordinator(Store(), venue, purchases.Object, dryRun: false, ledger);

        await coordinator.RunAsync();

        venue.Verify(m => m.CancelOrderAsync(Ref, It.IsAny<CancellationToken>()), Times.Once);
        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.Status == PurchaseStatus.OrderRemoved), It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(ledger.Get(Key), Is.Null);
    }

    [Test]
    public async Task WinnerExhausts_SiblingTakesOverOrder()
    {
        var first = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m, quantity: 1);
        var second = Item(basePrice: 10m, maxPrice: 14m, capped: true, step: 0.1m, quantity: 3);
        var venue = Venue(
            activeOrders: new Dictionary<string, decimal> { [Hash] = 10m },
            fills: [Fill(777, 9m, first.ActiveSince.AddMinutes(1))]);
        var purchases = new Mock<IPurchaseLogStore>();
        purchases.Setup(p => p.HasFillAsync(OperatorId.Tm, 777, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var ledger = new LiveOrderBook();
        ledger.Set(Key, 10m, 1);
        var coordinator = Coordinator(Store(first, second), venue, purchases.Object, dryRun: false, ledger);

        await coordinator.RunAsync();

        Assert.That(first.IsActive, Is.False);
        venue.Verify(m => m.PlaceOrderAsync(Ref, 10m, 3, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task BotStopped_CancelsTrackedOrders()
    {
        var venue = Venue();
        var ledger = new LiveOrderBook();
        ledger.Set(Key, 10m, 1);
        var coordinator = Coordinator(Store(), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, ledger, running: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.CancelAllOrdersAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(ledger.Entries(), Is.Empty);
    }

    [Test]
    public async Task CancelOrdersAsync_BulkCancelsOncePerOperatorAndClearsLedger()
    {
        const string other = "AWP | Asiimov (Field-Tested)";
        var venue = Venue();
        var ledger = new LiveOrderBook();
        ledger.Set(Key, 10m, 1);
        ledger.Set(new ItemKey(OperatorId.Tm, other, TestOperator.SubVenue), 5m, 2);
        var coordinator = Coordinator(Store(), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, ledger);

        await coordinator.CancelOrdersAsync();

        venue.Verify(m => m.CancelAllOrdersAsync(It.Is<IReadOnlyCollection<ItemRef>>(r => r.Count == 2), It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(ledger.Entries(), Is.Empty);
    }

    [Test]
    public async Task CancelOrdersAsync_WhenAVenueFails_ReportsNotCleared()
    {
        var venue = Venue();
        venue.Setup(m => m.CancelAllOrdersAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException());
        var ledger = new LiveOrderBook();
        ledger.Set(Key, 10m, 1);
        var coordinator = Coordinator(Store(), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, ledger);

        Assert.That(await coordinator.CancelOrdersAsync(), Is.False);
    }

    [Test]
    public async Task CancelOrdersAsync_WhenEveryVenueCancels_ReportsCleared()
    {
        var ledger = new LiveOrderBook();
        ledger.Set(Key, 10m, 1);
        var coordinator = Coordinator(Store(), Venue(), Mock.Of<IPurchaseLogStore>(), dryRun: false, ledger);

        Assert.That(await coordinator.CancelOrdersAsync(), Is.True);
    }

    [Test]
    public async Task CancelOrdersAsync_InDryRunWithLiveOrdersStillInTheLedger_ReportsNotCleared()
    {
        var ledger = new LiveOrderBook();
        ledger.Set(Key, 10m, 1);
        var coordinator = Coordinator(Store(), Venue(), Mock.Of<IPurchaseLogStore>(), dryRun: true, ledger);

        Assert.That(await coordinator.CancelOrdersAsync(), Is.False);
    }

    [Test]
    public async Task OperatorWithoutBuying_IsSkipped()
    {
        var item = Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m);
        var quotesOnly = new Mock<IOperator>();
        quotesOnly.SetupGet(o => o.Id).Returns(OperatorId.Steam);
        var purchases = new Mock<IPurchaseLogStore>();
        var coordinator = Coordinator(Store(item), TestOperator.Registry(quotesOnly.Object), purchases.Object, dryRun: false);

        await coordinator.RunAsync();

        purchases.Verify(p => p.AddAsync(It.IsAny<PurchaseLog>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task PausedVenue_IsNotTraded()
    {
        var venue = TestOperator.Create();
        venue.Setup(m => m.GetBookAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>())).ReturnsAsync(new OrderBookSnapshot([new BookLevel(9m, 1)], []));
        var paused = OperatorConfig.ForVenue(TestOperator.Rules());
        paused.Disable();
        var coordinator = Coordinator(
            Store(Item(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m)),
            TestOperator.Registry(venue.Object),
            Mock.Of<IPurchaseLogStore>(),
            dryRun: false,
            configs: TestCurrencySync.Configs(paused));

        await coordinator.RunAsync();

        venue.Verify(m => m.PlaceOrderAsync(It.IsAny<ItemRef>(), It.IsAny<decimal>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }
    private static OrderFill Fill(long itemId, decimal price, DateTimeOffset executedAt) =>
        new(Hash, itemId, price, executedAt, TestOperator.SubVenue);

    private static BuyItem Item(decimal basePrice, decimal maxPrice, bool capped, decimal step, int quantity = 1, Currency? currency = null) =>
        BuyItem.Create(TestOperator.Rules(), TestOperator.SubVenue, "AK", Hash, null, null, currency ?? Currency.Usd, basePrice, maxPrice, capped, false, step, quantity, false, null);

    private static Mock<IBuyItemStore> Store(params BuyItem[] items)
    {
        var store = new Mock<IBuyItemStore>();
        store.Setup(s => s.ListEnabledAsync(It.IsAny<CancellationToken>())).ReturnsAsync([.. items]);
        return store;
    }

    private static Mock<ITestOperator> Venue(
        IReadOnlyDictionary<string, decimal>? bestBids = null,
        IReadOnlyDictionary<string, decimal>? activeOrders = null,
        IReadOnlyList<OrderFill>? fills = null,
        IReadOnlyDictionary<string, IReadOnlyList<BookLevel>>? bidLadders = null)
    {
        var venue = TestOperator.Create();
        var bids = bestBids ?? new Dictionary<string, decimal>();
        venue.Setup(m => m.GetBookAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ItemRef item, CancellationToken _) =>
            {
                if (bidLadders != null && bidLadders.TryGetValue(item.MarketHashName, out var ladder))
                {
                    return new OrderBookSnapshot(ladder, []);
                }

                return bids.TryGetValue(item.MarketHashName, out var b)
                    ? new OrderBookSnapshot([new BookLevel(b, 1)], [])
                    : new OrderBookSnapshot([], []);
            });
        venue.Setup(m => m.GetActiveOrdersAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([.. (activeOrders ?? new Dictionary<string, decimal>()).Select(o => new RestingOrder(new ItemRef(o.Key, null, TestOperator.SubVenue), o.Value))]);
        venue.Setup(m => m.GetFillsAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>())).ReturnsAsync(fills ?? []);
        venue.Setup(m => m.GetBalanceAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new OperatorBalance(1000m, "USD"));
        venue.Setup(m => m.CancelAllOrdersAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>())).ReturnsAsync(1);
        return venue;
    }

    private static AutoBidCoordinator Coordinator(Mock<IBuyItemStore> watchItems, Mock<ITestOperator> venue, IPurchaseLogStore purchases, bool dryRun, LiveOrderBook? ledger = null, bool running = true, IDesktopNotifier? notifier = null) =>
        Coordinator(watchItems, TestOperator.Registry(venue.Object), purchases, dryRun, ledger, running, notifier: notifier);

    private static AutoBidCoordinator Coordinator(Mock<IBuyItemStore> watchItems, IOperatorRegistry operators, IPurchaseLogStore purchases, bool dryRun, LiveOrderBook? ledger = null, bool running = true, OperatorConfigs? configs = null, ItemRefreshSchedule? schedule = null, IDesktopNotifier? notifier = null)
    {
        var policy = new Mock<IBuyExecutionPolicy>();
        policy.SetupGet(p => p.DryRun).Returns(dryRun);
        var botState = new Mock<IBotState>();
        botState.SetupGet(b => b.Current).Returns(new BotStatus(running, false, null));
        return new AutoBidCoordinator(watchItems.Object, operators, purchases, policy.Object, botState.Object, new SimulatedOrderBook(), ledger ?? new LiveOrderBook(), configs ?? TestCurrencySync.Configs(), TestCurrencySync.Confirmed(), schedule ?? new ItemRefreshSchedule(TimeProvider.System), Notifications(notifier ?? new NullDesktopNotifier()), NullLogger<AutoBidCoordinator>.Instance);
    }

    private static TradeNotifier Notifications(IDesktopNotifier notifier)
    {
        var settings = new Mock<ISettingsStore>();
        settings.Setup(s => s.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new SkinAuto.Client.Domain.Settings());
        return new TradeNotifier(notifier, Mock.Of<ISteamConfirmations>(), settings.Object, TestProfiles.Only(), NullLogger<TradeNotifier>.Instance);
    }
}