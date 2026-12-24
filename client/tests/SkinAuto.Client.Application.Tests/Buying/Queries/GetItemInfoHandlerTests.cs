using Moq;
using SkinAuto.Client.Application.Buying.Queries;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Tests.Buying.Queries;

public class GetItemInfoHandlerTests
{
    private static readonly ItemRef Ref = new("x", null, TestOperator.SubVenue);

    private static GetItemInfoHandler Handler(ItemMarketInfo? info)
    {
        var venue = TestOperator.Create();
        venue.Setup(x => x.GetHistoryAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>())).ReturnsAsync(info);
        return new GetItemInfoHandler(TestOperator.Registry(venue.Object));
    }

    [Test]
    public async Task Handle_MissingInfo_ReturnsNull()
    {
        var result = await Handler(null).HandleAsync(OperatorId.Tm, Ref);

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task Handle_SortsSalesDescending_AndCapsAtTwelve()
    {
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var history = Enumerable.Range(0, 20).Select(i => new ItemSale(start.AddDays(i), i)).ToList();

        var result = await Handler(new ItemMarketInfo(1m, 100m, 50m, history)).HandleAsync(OperatorId.Tm, Ref);

        Assert.That(result!.Sales, Has.Count.EqualTo(12));
        Assert.That(result.Sales[0].At, Is.GreaterThan(result.Sales[1].At));
        Assert.That(result.Min, Is.EqualTo(1m));
        Assert.That(result.Average, Is.EqualTo(50m));
    }

    [Test]
    public async Task Handle_VenueCannotQuote_ReturnsNull()
    {
        var bare = new Mock<IOperator>();
        bare.SetupGet(o => o.Id).Returns(OperatorId.Tm);

        var result = await new GetItemInfoHandler(TestOperator.Registry(bare.Object)).HandleAsync(OperatorId.Tm, Ref);

        Assert.That(result, Is.Null);
    }
}