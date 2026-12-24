using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Tests.Domain;

public class OrderBookTests
{
    [Test]
    public void BidPosition_IsOne_WhenNoBidIsHigher()
    {
        List<BookLevel> bids = [new(9m, 1), new(8m, 1)];

        Assert.That(OrderBook.BidPosition(bids, 9m), Is.EqualTo(1));
    }

    [Test]
    public void BidPosition_CountsHigherBids()
    {
        List<BookLevel> bids = [new(7m, 1), new(6m, 1), new(5m, 1)];

        Assert.That(OrderBook.BidPosition(bids, 5m), Is.EqualTo(3));
    }

    [Test]
    public void BidPosition_IsNull_WhenLadderEmpty()
    {
        Assert.That(OrderBook.BidPosition([], 5m), Is.Null);
    }

    [Test]
    public void AskRange_SolePriceLevel_IsSinglePosition()
    {
        List<BookLevel> asks = [new(5m, 1), new(6m, 1)];

        Assert.That(OrderBook.AskRange(asks, 5m), Is.EqualTo(new QueueRange(1, 1)));
    }

    [Test]
    public void AskRange_CountsCheaperListingsByQuantity()
    {
        List<BookLevel> asks = [new(5m, 2), new(6m, 1)];

        Assert.That(OrderBook.AskRange(asks, 6m), Is.EqualTo(new QueueRange(3, 3)));
    }

    [Test]
    public void AskRange_TiedAtOurPrice_SpansTheBlock()
    {
        List<BookLevel> asks = [new(5m, 3)];

        Assert.That(OrderBook.AskRange(asks, 5m), Is.EqualTo(new QueueRange(1, 3)));
    }

    [Test]
    public void AskRange_IsNull_WhenLadderEmpty()
    {
        Assert.That(OrderBook.AskRange([], 5m), Is.Null);
    }
}