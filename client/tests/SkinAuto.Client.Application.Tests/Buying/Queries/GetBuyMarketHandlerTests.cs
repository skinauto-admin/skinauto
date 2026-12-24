using Moq;
using SkinAuto.Client.Application.Bot.Books;
using SkinAuto.Client.Application.Buying.Queries;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Tests.Buying.Queries;

public class GetBuyMarketHandlerTests
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";

    private static readonly ItemRef Ref = new(Hash, null, TestOperator.SubVenue);

    private static BuyItem Item() =>
        BuyItem.Create(TestOperator.Rules(), TestOperator.SubVenue, "AK", Hash, null, null, Currency.Usd, 10m, 12m, true, false, 0.1m, 1, false, null);

    private static GetBuyMarketHandler Handler(BuyItem item, decimal? myBid, IReadOnlyList<BookLevel> bids)
    {
        var venue = QuotingVenue();
        venue.Setup(m => m.GetActiveOrdersAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(myBid is { } b ? [new RestingOrder(Ref, b)] : []);
        venue.Setup(m => m.GetBookAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderBookSnapshot(bids, []));

        return Handler(item, venue.Object, dryRun: false, new SimulatedOrderBook());
    }

    private static GetBuyMarketHandler Handler(BuyItem item, ITestOperator venue, bool dryRun, SimulatedOrderBook simulated)
    {
        var store = new Mock<IBuyItemStore>();
        store.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([item]);
        var policy = new Mock<IBuyExecutionPolicy>();
        policy.SetupGet(p => p.DryRun).Returns(dryRun);
        return new GetBuyMarketHandler(store.Object, TestOperator.Registry(venue), policy.Object, simulated);
    }

    [Test]
    public async Task Position_IsOne_WhenWeAreTheTopBid()
    {
        var item = Item();
        var result = await Handler(item, myBid: 9m, bids: [new BookLevel(9m, 1)]).HandleAsync();

        Assert.That(result[item.Id].Position, Is.EqualTo(1));
    }

    [Test]
    public async Task Position_CountsHigherBids()
    {
        var item = Item();
        var result = await Handler(item, myBid: 5m, bids: [new BookLevel(7m, 1), new BookLevel(6m, 1), new BookLevel(5m, 1)]).HandleAsync();

        Assert.That(result[item.Id].Position, Is.EqualTo(3));
    }

    [Test]
    public async Task Position_IsNull_WithoutAnActiveOrder()
    {
        var item = Item();
        var result = await Handler(item, myBid: null, bids: [new BookLevel(9m, 1)]).HandleAsync();

        Assert.That(result[item.Id].Position, Is.Null);
    }

    [Test]
    public async Task Position_IsNull_WhenLadderEmpty()
    {
        var item = Item();
        var result = await Handler(item, myBid: 5m, bids: []).HandleAsync();

        Assert.That(result[item.Id].Position, Is.Null);
    }

    private static Mock<ITestOperator> QuotingVenue()
    {
        var venue = TestOperator.Create();
        venue.Setup(m => m.GetQuotesAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, Quote> { [Hash] = new(11m, 9m) });
        return venue;
    }

    [Test]
    public async Task DryRun_UsesSimulatedOrders_ForMyBid()
    {
        var item = Item();
        var venue = QuotingVenue();
        venue.Setup(m => m.GetBookAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderBookSnapshot([new BookLevel(8m, 1)], []));
        var simulated = new SimulatedOrderBook();
        simulated.Set(ItemKey.For(OperatorId.Tm, Ref), 8m);

        var result = await Handler(item, venue.Object, dryRun: true, simulated).HandleAsync();

        Assert.That(result[item.Id].MyBid, Is.EqualTo(8m));
    }

    [Test]
    public async Task QuotesThrow_SkipsOperator()
    {
        var venue = TestOperator.Create();
        venue.Setup(m => m.GetQuotesAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException());

        var result = await Handler(Item(), venue.Object, dryRun: true, new SimulatedOrderBook()).HandleAsync();

        Assert.That(result, Is.Empty);
    }

    [Test]
    public async Task ActiveOrdersThrow_TreatedAsNoOrders()
    {
        var item = Item();
        var venue = QuotingVenue();
        venue.Setup(m => m.GetActiveOrdersAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException());

        var result = await Handler(item, venue.Object, dryRun: false, new SimulatedOrderBook()).HandleAsync();

        Assert.That(result[item.Id].MyBid, Is.Null);
        Assert.That(result[item.Id].Price, Is.EqualTo(11m));
    }

    [Test]
    public async Task PositionUnreadable_WhenBookThrows()
    {
        var item = Item();
        var venue = QuotingVenue();
        venue.Setup(m => m.GetActiveOrdersAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new RestingOrder(Ref, 9m)]);
        venue.Setup(m => m.GetBookAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException());

        var result = await Handler(item, venue.Object, dryRun: false, new SimulatedOrderBook()).HandleAsync();

        Assert.That(result[item.Id].MyBid, Is.EqualTo(9m));
        Assert.That(result[item.Id].Position, Is.Null);
    }
}