using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SkinAuto.Client.Application.Bot.Books;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Tests.Bot.Coordinators;

public class AutoSellCoordinatorTests
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";

    private static readonly ItemRef Ref = new(Hash, null, TestOperator.SubVenue);

    private static readonly ItemKey Key = ItemKey.For(OperatorId.Tm, Ref);

    [Test]
    public async Task NoCompetition_ListsUnlistedCopiesAtBasePrice()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue(inventory: [new InventoryItem(77, Hash, true, true, TestOperator.SubVenue)]);
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.ListAsync(It.Is<IReadOnlyList<SaleAdd>>(a => a.Single() == new SaleAdd(77, 12m, TestOperator.SubVenue)), It.IsAny<CancellationToken>()), Times.Once);
    }

    // A Steam market purchase is owned but locked on both flags for seven days. The rule stays enabled and the engine
    // simply lists nothing, so the copy goes up by itself once the lock clears.
    [Test]
    public async Task LockedCopy_IsNotListedAndTheRuleIsLeftStanding()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue(inventory: [new InventoryItem(77, Hash, Tradable: false, Marketable: false, TestOperator.SubVenue)]);
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.ListAsync(It.IsAny<IReadOnlyList<SaleAdd>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // Tradable but not marketable is the shape a Steam market purchase takes once its trade hold lifts but its market
    // lock has not - filtering on Tradable alone would list it and have Steam refuse.
    [Test]
    public async Task TradableButNotMarketable_IsStillNotListed()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue(inventory: [new InventoryItem(77, Hash, Tradable: true, Marketable: false, TestOperator.SubVenue)]);
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.ListAsync(It.IsAny<IReadOnlyList<SaleAdd>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task ListedAboveTarget_IsRepriced()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue(listings: [Listing(1, 20m, status: 1)], asks: [new BookLevel(15m, 1)]);
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.RepriceAsync(Ref, 12m, It.IsAny<CancellationToken>()), Times.Once);
    }

    // TM answers a rate-limited reprice with an envelope that says success and an item that says too_often. Recording the
    // price we asked for would make one refusal permanent: the next cycle would compare the book against a price we were
    // never at, find nothing to do, and leave the listing above the whole ladder for as long as the bot ran.
    [Test]
    public async Task RepriceRefused_KeepsTheOldPriceInTheLedger()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue(listings: [Listing(1, 20m, status: 1)], asks: [new BookLevel(15m, 1)], repriceAccepted: false);
        var ledger = new LiveSellBook();
        ledger.Set(Key, 20m, 1);
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, ledger);

        await coordinator.RunAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ledger.Get(Key)?.Price, Is.EqualTo(20m));
            venue.Verify(m => m.RepriceAsync(Ref, 12m, It.IsAny<CancellationToken>()), Times.Once);
        }
    }

    // An ask side the venue would not show is not an empty one, and empty reads as "no rival" - which is permission to
    // climb back to base. The listing has to be left exactly where it is until a ladder can actually be read.
    [Test]
    public async Task AskBookUnreadable_LeavesTheListingAlone()
    {
        var venue = Venue(listings: [Listing(1, 11m, status: 1)], asksKnown: false);
        var coordinator = Coordinator(Store(Item(basePrice: 12m, minPrice: 10m)), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false);

        await coordinator.RunAsync();

        using (Assert.EnterMultipleScope())
        {
            venue.Verify(m => m.RepriceAsync(It.IsAny<ItemRef>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
            venue.Verify(m => m.ListAsync(It.IsAny<IReadOnlyList<SaleAdd>>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    // A new copy joins the ladder at the price the copies already on it are really at. Listing it at the target while a
    // refusal holds the rest back put our own two copies on either side of the rival and undercut us with ourselves.
    [Test]
    public async Task RepriceRefused_ListsTheNewCopyAtThePriceTheOldOneIsStillAt()
    {
        var item = Item(basePrice: 12m, minPrice: 10m, quantity: 2);
        var venue = Venue(
            listings: [Listing(1, 20m, status: 1)],
            inventory: [new InventoryItem(77, Hash, true, true, TestOperator.SubVenue)],
            asks: [new BookLevel(15m, 1)],
            repriceAccepted: false);
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false);

        await coordinator.RunAsync();

        venue.Verify(
            m => m.ListAsync(It.Is<IReadOnlyList<SaleAdd>>(a => a.Single() == new SaleAdd(77, 20m, TestOperator.SubVenue)), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // Listing fresh copies and repricing the old ones happen in the same pass, so a refusal on the second must not throw
    // away what the first did. Returning early here used to skip the ledger write altogether, leaving the stale-listing
    // sweep working from a count short by every copy just placed.
    [Test]
    public async Task RepriceRefused_StillRecordsTheCopiesListedInTheSamePass()
    {
        var item = Item(basePrice: 12m, minPrice: 10m, quantity: 2);
        var venue = Venue(
            listings: [Listing(1, 20m, status: 1)],
            inventory: [new InventoryItem(77, Hash, true, true, TestOperator.SubVenue)],
            asks: [new BookLevel(15m, 1)],
            repriceAccepted: false);
        var ledger = new LiveSellBook();
        ledger.Set(Key, 20m, 1);
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, ledger);

        await coordinator.RunAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ledger.Get(Key)?.Price, Is.EqualTo(20m));
            Assert.That(ledger.Get(Key)?.Count, Is.EqualTo(2));
        }
    }

    // The venue's ladder trails its own writes, so for a moment after a reprice the book still reports the price we just
    // left - and a price below ours that the book does not call ours reads as a rival. This is what walked the ask down
    // against nothing on market.csgo.com and tripped its reprice rate limit. The window suppresses the move; once it has
    // passed, the same decision goes through.
    [Test]
    public async Task RepricedMomentsAgo_HoldsUntilTheWindowPasses_ThenMoves()
    {
        var time = new AdvanceableClock(new DateTimeOffset(2026, 9, 27, 14, 49, 26, TimeSpan.Zero));
        var cooldown = new RepriceCooldown(time);
        cooldown.ShouldReprice(Key);
        var venue = Venue(listings: [Listing(1, 20m, status: 1)], asks: [new BookLevel(15m, 1)]);

        var tooSoon = Coordinator(Store(Item(12m, 10m)), venue, Mock.Of<IPurchaseLogStore>(), false, cooldown: cooldown);
        await tooSoon.RunAsync();
        var duringWindow = venue.Invocations.Count(i => i.Method.Name == nameof(IOperatorSelling.RepriceAsync));

        time.Advance(TimeSpan.FromSeconds(46));
        var afterWindow = Coordinator(Store(Item(12m, 10m)), venue, Mock.Of<IPurchaseLogStore>(), false, cooldown: cooldown);
        await afterWindow.RunAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(duringWindow, Is.Zero);
            venue.Verify(m => m.RepriceAsync(Ref, 12m, It.IsAny<CancellationToken>()), Times.Once);
        }
    }

    [Test]
    public async Task RepriceAccepted_RecordsTheNewPriceInTheLedger()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue(listings: [Listing(1, 20m, status: 1)], asks: [new BookLevel(15m, 1)]);
        var ledger = new LiveSellBook();
        ledger.Set(Key, 20m, 1);
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, ledger);

        await coordinator.RunAsync();

        Assert.That(ledger.Get(Key)?.Price, Is.EqualTo(12m));
    }

    [Test]
    public async Task AlreadyCheapestWithinRange_IsLeftAlone()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue(listings: [Listing(1, 12m, status: 1)], asks: [new BookLevel(12m, 1), new BookLevel(15m, 1)]);
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.RepriceAsync(It.IsAny<ItemRef>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task SoldListing_IsRecordedAndCountedDown()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue(listings: [Listing(999, 12m, status: 2)]);
        var purchases = new Mock<IPurchaseLogStore>();
        purchases.Setup(p => p.HasFillAsync(OperatorId.Tm, 999, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var store = Store(item);
        var coordinator = Coordinator(store, venue, purchases.Object, dryRun: false);

        await coordinator.RunAsync();

        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.MarketItemId == 999 && l.Status == PurchaseStatus.Sold), It.IsAny<CancellationToken>()), Times.Once);
        store.Verify(s => s.UpdateAsync(item, It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(item.Quantity, Is.Zero);
    }

    [Test]
    public async Task SoldListing_AlreadyLogged_IsNotRecordedTwice()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue(listings: [Listing(999, 12m, status: 2)]);
        var purchases = new Mock<IPurchaseLogStore>();
        purchases.Setup(p => p.HasFillAsync(OperatorId.Tm, 999, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var coordinator = Coordinator(Store(item), venue, purchases.Object, dryRun: false);

        await coordinator.RunAsync();

        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.Status == PurchaseStatus.Sold), It.IsAny<CancellationToken>()), Times.Never);
        Assert.That(item.Quantity, Is.EqualTo(1));
    }

    [Test]
    public async Task SoldListing_FromBeforeTheRuleWasListed_IsNotOurs()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue(listings: [Listing(999, 12m, status: 2) with { SoldAt = item.ListedSince.AddDays(-1) }]);
        var purchases = new Mock<IPurchaseLogStore>();
        var coordinator = Coordinator(Store(item), venue, purchases.Object, dryRun: false);

        await coordinator.RunAsync();

        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.Status == PurchaseStatus.Sold), It.IsAny<CancellationToken>()), Times.Never);
        Assert.That(item.Quantity, Is.EqualTo(1));
    }

    [Test]
    public async Task SoldListing_AfterTheRuleWasListed_IsRecorded()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue(listings: [Listing(999, 12m, status: 2) with { SoldAt = item.ListedSince.AddMinutes(1) }]);
        var purchases = new Mock<IPurchaseLogStore>();
        var coordinator = Coordinator(Store(item), venue, purchases.Object, dryRun: false);

        await coordinator.RunAsync();

        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.MarketItemId == 999 && l.Status == PurchaseStatus.Sold), It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(item.Quantity, Is.Zero);
    }

    [Test]
    public async Task SoldListing_FromAnotherSubVenue_IsNotOurs()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue(listings: [Listing(999, 12m, status: 2) with { OperatorRef = TestOperator.OtherSubVenue }]);
        var purchases = new Mock<IPurchaseLogStore>();
        var coordinator = Coordinator(Store(item), venue, purchases.Object, dryRun: false);

        await coordinator.RunAsync();

        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.Status == PurchaseStatus.Sold), It.IsAny<CancellationToken>()), Times.Never);
        Assert.That(item.Quantity, Is.EqualTo(1));
    }

    [Test]
    public async Task UnwantedListing_IsRemovedAndDroppedFromTheLedger()
    {
        var venue = Venue(listings: [Listing(1, 12m, status: 1)]);
        var ledger = new LiveSellBook();
        ledger.Set(Key, 12m, 1);
        var purchases = new Mock<IPurchaseLogStore>();
        var coordinator = Coordinator(Store(), venue, purchases.Object, dryRun: false, ledger);

        await coordinator.RunAsync();

        venue.Verify(m => m.RemoveAsync(Ref, It.IsAny<CancellationToken>()), Times.Once);
        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.Status == PurchaseStatus.SaleRemoved), It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(ledger.Get(Key), Is.Null);
    }

    [Test]
    public async Task LedgeredListing_IsRemovedEvenWhenTheFeedOmitsIt()
    {
        var venue = Venue();
        var ledger = new LiveSellBook();
        ledger.Set(Key, 12m, 1);
        var coordinator = Coordinator(Store(), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, ledger);

        await coordinator.RunAsync();

        venue.Verify(m => m.RemoveAsync(Ref, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task MismatchedCurrency_IsNotListed_ButItsListingIsRetired()
    {
        var item = Item(basePrice: 12m, minPrice: 10m, currency: Currency.Rub);
        var venue = Venue(listings: [Listing(1, 12m, status: 1)]);
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.ListAsync(It.IsAny<IReadOnlyList<SaleAdd>>(), It.IsAny<CancellationToken>()), Times.Never);
        venue.Verify(m => m.RemoveAsync(Ref, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task DryRun_ListsNothingLive_ButLogsTheIntendedAsk()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var purchases = new Mock<IPurchaseLogStore>();
        var venue = Venue();
        var coordinator = Coordinator(Store(item), venue, purchases.Object, dryRun: true);

        await coordinator.RunAsync();

        venue.Verify(m => m.ListAsync(It.IsAny<IReadOnlyList<SaleAdd>>(), It.IsAny<CancellationToken>()), Times.Never);
        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.Status == PurchaseStatus.SaleListed && l.Price == 12m), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task QueuePosition_IsRecordedFromTheAskLadder()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue(listings: [Listing(1, 12m, status: 1)], asks: [new BookLevel(12m, 1), new BookLevel(15m, 1)]);
        var positions = new SellQueuePositions();
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, positions: positions);

        await coordinator.RunAsync();

        Assert.That(positions.Get(Key), Is.Not.Null);
    }

    [Test]
    public async Task CancelListingsAsync_WhenAVenueFails_ReportsNotCleared()
    {
        var venue = Venue();
        venue.Setup(m => m.RemoveAllAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException());
        var ledger = new LiveSellBook();
        ledger.Set(Key, 12m, 1);
        var coordinator = Coordinator(Store(), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, ledger);

        Assert.That(await coordinator.CancelListingsAsync(), Is.False);
    }

    [Test]
    public async Task CancelListingsAsync_WhenEveryVenueRemoves_ReportsCleared()
    {
        var ledger = new LiveSellBook();
        ledger.Set(Key, 12m, 1);
        var coordinator = Coordinator(Store(), Venue(), Mock.Of<IPurchaseLogStore>(), dryRun: false, ledger);

        Assert.That(await coordinator.CancelListingsAsync(), Is.True);
    }

    [Test]
    public async Task CancelListingsAsync_InDryRunWithLiveListingsStillInTheLedger_ReportsNotCleared()
    {
        var ledger = new LiveSellBook();
        ledger.Set(Key, 12m, 1);
        var coordinator = Coordinator(Store(), Venue(), Mock.Of<IPurchaseLogStore>(), dryRun: true, ledger);

        Assert.That(await coordinator.CancelListingsAsync(), Is.False);
    }

    [Test]
    public async Task BotStopped_ClearsEveryListingAndTheLedger()
    {
        var venue = Venue();
        var ledger = new LiveSellBook();
        ledger.Set(Key, 12m, 1);
        var positions = new SellQueuePositions();
        positions.Set(Key, new QueueRange(1, 2));
        var coordinator = Coordinator(Store(), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, ledger, positions, running: false);

        await coordinator.RunAsync();

        venue.Verify(m => m.RemoveAllAsync(It.Is<IReadOnlyCollection<ItemRef>>(r => r.Single() == Ref), It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(ledger.Entries(), Is.Empty);
        Assert.That(positions.Get(Key), Is.Null);
    }
    // Each venue is polled at its own interval, and the gate sits after the stale-listing sweep: narrowing that sweep
    // would read a merely not-due item as one the user had stopped wanting, and pull the listing it is holding.
    [Test]
    public async Task ItemNotYetDueAnotherQuote_IsNeitherRepricedNorDelisted()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue(listings: [Listing(77, 12m, 1)], inventory: [new InventoryItem(77, Hash, true, true, TestOperator.SubVenue)]);
        var schedule = new ItemRefreshSchedule(TimeProvider.System);
        schedule.MarkQuoted(RefreshPurpose.Sell, Key);
        var coordinator = Coordinator(Store(item), venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, schedule: schedule);

        await coordinator.RunAsync();

        using (Assert.EnterMultipleScope())
        {
            venue.Verify(m => m.GetBookAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>()), Times.Never);
            venue.Verify(m => m.RemoveAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    // A copy that sold just before selling stopped is delivered while it is off, so the pass after the restart first sees
    // it past handover - with no date on the row, having watched it listed is what makes it ours.
    [Test]
    public async Task SaleHandedOverWhileSellingWasOff_IsRecordedWhenTheCopyWasSeenListed()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue();
        venue.SetupSequence(m => m.GetListingsAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Listing(999, 12m, status: 1)])
            .ReturnsAsync([Listing(999, 12m, status: 7)]);
        var purchases = new Mock<IPurchaseLogStore>();
        var coordinator = Coordinator(Store(item), venue, purchases.Object, dryRun: false);

        await coordinator.RunAsync();
        await coordinator.RunAsync();

        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.MarketItemId == 999 && l.Status == PurchaseStatus.Sold), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task SaleAlreadyHandedOver_NeverSeenListed_IsNotClaimed()
    {
        var item = Item(basePrice: 12m, minPrice: 10m);
        var venue = Venue(listings: [Listing(999, 12m, status: 7)]);
        var purchases = new Mock<IPurchaseLogStore>();
        var coordinator = Coordinator(Store(item), venue, purchases.Object, dryRun: false);

        await coordinator.RunAsync();

        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.Status == PurchaseStatus.Sold), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static SaleListing Listing(long itemId, decimal price, int status) =>
        new(itemId, Hash, price, status, 0, TestOperator.SubVenue);

    private static SellItem Item(decimal basePrice, decimal minPrice, Currency? currency = null, int quantity = 1) =>
        SellItem.Create(TestOperator.Rules(), TestOperator.SubVenue, "AK", Hash, null, null, currency ?? Currency.Usd, basePrice, minPrice, capped: true, undercut: false, 0.1m, quantity);

    private static Mock<ISellItemStore> Store(params SellItem[] items)
    {
        var store = new Mock<ISellItemStore>();
        store.Setup(s => s.ListEnabledAsync(It.IsAny<CancellationToken>())).ReturnsAsync([.. items]);
        return store;
    }

    private static Mock<ITestOperator> Venue(
        IReadOnlyList<SaleListing>? listings = null,
        IReadOnlyList<BookLevel>? asks = null,
        IReadOnlyList<InventoryItem>? inventory = null,
        bool repriceAccepted = true,
        bool asksKnown = true)
    {
        var venue = TestOperator.Create();
        venue.Setup(m => m.RepriceAsync(It.IsAny<ItemRef>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>())).ReturnsAsync(repriceAccepted);
        venue.Setup(m => m.GetListingsAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>())).ReturnsAsync(listings ?? []);
        venue.Setup(m => m.GetBookAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>())).ReturnsAsync(new OrderBookSnapshot([], asks ?? [], asksKnown));
        venue.Setup(m => m.GetInventoryAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>())).ReturnsAsync(inventory ?? []);
        venue.Setup(m => m.RemoveAllAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>())).ReturnsAsync(1);
        return venue;
    }

    private static AutoSellCoordinator Coordinator(
        Mock<ISellItemStore> sellItems,
        Mock<ITestOperator> venue,
        IPurchaseLogStore purchases,
        bool dryRun,
        LiveSellBook? ledger = null,
        SellQueuePositions? positions = null,
        bool running = true,
        ItemRefreshSchedule? schedule = null,
        RepriceCooldown? cooldown = null) =>
        Coordinator(sellItems, TestOperator.Registry(venue.Object), purchases, dryRun, ledger, positions, running, schedule, cooldown);

    private static AutoSellCoordinator Coordinator(
        Mock<ISellItemStore> sellItems,
        IOperatorRegistry operators,
        IPurchaseLogStore purchases,
        bool dryRun,
        LiveSellBook? ledger = null,
        SellQueuePositions? positions = null,
        bool running = true,
        ItemRefreshSchedule? schedule = null,
        RepriceCooldown? cooldown = null)
    {
        var policy = new Mock<IBuyExecutionPolicy>();
        policy.SetupGet(p => p.DryRun).Returns(dryRun);
        var botState = new Mock<IBotState>();
        botState.SetupGet(b => b.Current).Returns(new BotStatus(false, running, null));
        return new AutoSellCoordinator(
            sellItems.Object,
            operators,
            purchases,
            policy.Object,
            botState.Object,
            new SimulatedSellBook(),
            ledger ?? new LiveSellBook(),
            InventoryFor(operators),
            positions ?? new SellQueuePositions(),
            new SeenListings(),
            TestCurrencySync.Configs(),
            TestCurrencySync.Confirmed(),
            schedule ?? new ItemRefreshSchedule(TimeProvider.System),
            cooldown ?? new RepriceCooldown(TimeProvider.System),
            new TradeNotifier(Mock.Of<IDesktopNotifier>(), Mock.Of<ISteamConfirmations>(), QuietSettings(), TestProfiles.Only(), NullLogger<TradeNotifier>.Instance),
            NullLogger<AutoSellCoordinator>.Instance);
    }

    // Notifications off keeps the desktop notifier out of the assertions; TradeNotifierTests covers it on its own.
    private static ISettingsStore QuietSettings()
    {
        var store = new Mock<ISettingsStore>();
        store.Setup(s => s.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new SkinAuto.Client.Domain.Settings());
        return store.Object;
    }

    private static InventorySync InventoryFor(IOperatorRegistry operators)
    {
        var provider = new Mock<IServiceProvider>();
        provider.Setup(p => p.GetService(typeof(IOperatorRegistry))).Returns(operators);
        var scope = new Mock<IServiceScope>();
        scope.SetupGet(s => s.ServiceProvider).Returns(provider.Object);
        var factory = new Mock<IServiceScopeFactory>();
        factory.Setup(f => f.CreateScope()).Returns(scope.Object);
        return new InventorySync(factory.Object);
    }
}