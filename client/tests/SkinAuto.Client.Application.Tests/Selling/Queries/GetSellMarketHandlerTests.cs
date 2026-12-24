using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SkinAuto.Client.Application.Bot.Books;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Selling.Queries;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Tests.Selling.Queries;

public class GetSellMarketHandlerTests
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";

    private static readonly ItemKey Key = new(OperatorId.Tm, Hash, TestOperator.SubVenue);

    private static SellItem Item() =>
        SellItem.Create(TestOperator.Rules(), TestOperator.SubVenue, "AK", Hash, null, null, Currency.Usd, 12m, 10m, true, false, 0.1m, 1);

    private static SaleListing Listing(long itemId) => new(itemId, Hash, 11m, 1, 0, TestOperator.SubVenue);

    private static Mock<ITestOperator> Venue(params SaleListing[] listings) => Venue([], listings);

    private static Mock<ITestOperator> Venue(IReadOnlyList<InventoryItem> inventory, params SaleListing[] listings)
    {
        var venue = TestOperator.Create();
        venue.Setup(m => m.GetQuotesAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, Quote> { [Hash] = new(11m, null) });
        venue.Setup(m => m.GetListingsAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(listings);
        venue.Setup(m => m.GetInventoryAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(inventory);
        venue.Setup(m => m.GetBookAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderBookSnapshot([], [new BookLevel(11m, 1)]));
        return venue;
    }

    private static InventoryItem Copy(long assetId, bool locked = false) =>
        new(assetId, Hash, Tradable: !locked, Marketable: !locked, TestOperator.SubVenue);

    private static GetSellMarketHandler Handler(SellItem item, Mock<ITestOperator> venue, SellQueuePositions positions)
    {
        var store = new Mock<ISellItemStore>();
        store.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([item]);
        return new GetSellMarketHandler(store.Object, TestOperator.Registry(venue.Object), positions, TestOperator.Presenter(venue.Object), NullLogger<GetSellMarketHandler>.Instance);
    }

    // market.csgo.com's bulk catalog is a static file that 503s on its own; the book, listings and inventory still answer, so
    // the row keeps its copies and live price instead of blanking to "Synchronising".
    [Test]
    public async Task CatalogFailure_KeepsTheRowFromTheLiveReads()
    {
        var item = Item();
        var venue = Venue([Copy(1)]);
        venue.Setup(m => m.GetQuotesAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("503"));

        var result = await Handler(item, venue, new SellQueuePositions()).HandleAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result[item.Id].Owned, Is.EqualTo(1));
            Assert.That(result[item.Id].LowestAsk, Is.EqualTo(11m));
        }
    }

    // The lowest ask is read live off the book, not the bulk prices catalog which lagged minutes behind. Here the book's
    // cheapest ask (9) differs from the catalog quote (11) so the source is unambiguous.
    [Test]
    public async Task LowestAsk_ComesFromTheLiveBook_NotTheCatalog()
    {
        var item = Item();
        var venue = Venue();
        venue.Setup(m => m.GetBookAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderBookSnapshot([], [new BookLevel(9m, 1), new BookLevel(12m, 2)]));

        var result = await Handler(item, venue, new SellQueuePositions()).HandleAsync();

        Assert.That(result[item.Id].LowestAsk, Is.EqualTo(9m));
    }

    [Test]
    public async Task BestBid_IsNone_WhenTheLiveBookHasNoBuyOrders_WhateverTheCatalogSays()
    {
        var item = Item();
        var venue = Venue();
        venue.Setup(m => m.GetQuotesAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, Quote> { [Hash] = new(11m, 10m) });

        var result = await Handler(item, venue, new SellQueuePositions()).HandleAsync();

        Assert.That(result[item.Id].BestBid, Is.Null);
    }

    [Test]
    public async Task BestBid_FallsBackToTheCatalog_WhenTheBookCannotBeRead()
    {
        var item = Item();
        var venue = Venue();
        venue.Setup(m => m.GetQuotesAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, Quote> { [Hash] = new(11m, 10m) });
        venue.Setup(m => m.GetBookAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException());

        var result = await Handler(item, venue, new SellQueuePositions()).HandleAsync();

        Assert.That(result[item.Id].BestBid, Is.EqualTo(10m));
    }

    [Test]
    public async Task Position_ComesFromTheReconciledQueueRank()
    {
        var item = Item();
        var positions = new SellQueuePositions();
        positions.Set(Key, new QueueRange(1, 3));

        var result = await Handler(item, Venue(Listing(555)), positions).HandleAsync();

        Assert.That(result[item.Id].Position, Is.EqualTo(1));
        Assert.That(result[item.Id].PositionEnd, Is.EqualTo(3));
    }

    [Test]
    public async Task Position_IsNull_WhenNotListed()
    {
        var item = Item();
        var positions = new SellQueuePositions();
        positions.Set(Key, new QueueRange(1, 3));

        var result = await Handler(item, Venue(), positions).HandleAsync();

        Assert.That(result[item.Id].Position, Is.Null);
        Assert.That(result[item.Id].PositionEnd, Is.Null);
    }

    [Test]
    public async Task Owned_IncludesListedCopies_WhenInventoryReturnsNone()
    {
        var item = Item();

        var result = await Handler(item, Venue(Listing(555), Listing(556)), new SellQueuePositions()).HandleAsync();

        Assert.That(result[item.Id].Owned, Is.EqualTo(2));
    }

    // A rule whose only copies are locked lists nothing and is working correctly. Dropping those copies from the count
    // made that indistinguishable from owning none, which is the one case where silence reads as a bug.
    [Test]
    public async Task LockedCopies_AreCountedAsOwnedAndReportedAsLocked()
    {
        var item = Item();

        var result = await Handler(item, Venue([Copy(1, locked: true), Copy(2, locked: true)]), new SellQueuePositions()).HandleAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result[item.Id].Owned, Is.EqualTo(2));
            Assert.That(result[item.Id].Locked, Is.EqualTo(2));
        }
    }

    [Test]
    public async Task SomeLockedAndSomeListed_ReportsBothCounts()
    {
        var item = Item();

        var result = await Handler(item, Venue([Copy(1, locked: true), Copy(2)], Listing(555)), new SellQueuePositions()).HandleAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result[item.Id].Owned, Is.EqualTo(3));
            Assert.That(result[item.Id].Locked, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task SellableCopies_AreNotReportedAsLocked()
    {
        var item = Item();

        var result = await Handler(item, Venue([Copy(1)]), new SellQueuePositions()).HandleAsync();

        Assert.That(result[item.Id].Locked, Is.Zero);
    }

    [Test]
    public async Task ListingFromAnotherSubVenue_IsNotCountedAsOurs()
    {
        var item = Item();
        var venue = Venue(Listing(555) with { OperatorRef = TestOperator.OtherSubVenue });

        var result = await Handler(item, venue, new SellQueuePositions()).HandleAsync();

        Assert.That(result[item.Id].MyAsk, Is.Null);
        Assert.That(result[item.Id].Owned, Is.Zero);
    }

    [Test]
    public async Task VenueThatCannotQuote_IsSkipped()
    {
        var item = Item();
        var store = new Mock<ISellItemStore>();
        store.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([item]);
        var bare = new Mock<IOperator>();
        bare.SetupGet(o => o.Id).Returns(OperatorId.Tm);

        var result = await new GetSellMarketHandler(store.Object, TestOperator.Registry(bare.Object), new SellQueuePositions(), TestOperator.Presenter(bare.Object), NullLogger<GetSellMarketHandler>.Instance).HandleAsync();

        Assert.That(result, Is.Empty);
    }

    [Test]
    public async Task ReadFailure_SkipsTheOperator()
    {
        var item = Item();
        var venue = Venue();
        venue.Setup(m => m.GetListingsAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException());

        var result = await Handler(item, venue, new SellQueuePositions()).HandleAsync();

        Assert.That(result, Is.Empty);
    }
}