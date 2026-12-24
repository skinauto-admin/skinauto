using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Selling.Queries;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Tests.Selling.Queries;

public class GetInventoryHandlerTests
{
    private static Mock<ITestOperator> Venue(params InventoryItem[] items)
    {
        var venue = TestOperator.Create();
        venue.Setup(m => m.GetAllInventoryAsync(It.IsAny<CancellationToken>())).ReturnsAsync(items);
        venue.Setup(m => m.RefreshAllInventoryAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        return venue;
    }

    private static GetInventoryHandler Handler(Mock<ITestOperator> venue) =>
        new(TestOperator.Registry(venue.Object), TestOperator.Presenter(venue.Object), NewThrottle(), NullLogger<GetInventoryHandler>.Instance);

    private static GetInventoryHandler Handler(IOperatorRegistry registry, params IOperator[] presented) =>
        new(registry, TestOperator.Presenter(presented), NewThrottle(), NullLogger<GetInventoryHandler>.Instance);

    private static InventoryRefreshThrottle NewThrottle() => new(TimeProvider.System);

    [Test]
    public async Task Handle_GroupsByHash()
    {
        var venue = Venue(
            new InventoryItem(1, "AK", true, true, TestOperator.SubVenue),
            new InventoryItem(2, "AK", true, true, TestOperator.SubVenue));

        var result = await Handler(venue).HandleAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Has.Count.EqualTo(1));
            Assert.That(result[0].MarketHashName, Is.EqualTo("AK"));
            Assert.That(result[0].Count, Is.EqualTo(2));
            Assert.That(result[0].Locked, Is.Zero);
        }
    }

    // A copy held under a lock is still a copy the user owns, and the rule can be set up now: the bot lists it by itself
    // once the lock clears. Dropping it made the picker contradict what the user could see on the venue.
    [Test]
    public async Task Handle_KeepsLockedCopies_AndCountsThemSeparately()
    {
        var venue = Venue(
            new InventoryItem(1, "AK", true, true, TestOperator.SubVenue),
            new InventoryItem(2, "AK", Tradable: false, Marketable: false, TestOperator.SubVenue),
            new InventoryItem(3, "AWP", Tradable: false, Marketable: true, TestOperator.SubVenue));

        var result = await Handler(venue).HandleAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Single(r => r.MarketHashName == "AK").Count, Is.EqualTo(2));
            Assert.That(result.Single(r => r.MarketHashName == "AK").Locked, Is.EqualTo(1));
            Assert.That(result.Single(r => r.MarketHashName == "AWP").Locked, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task Handle_ReturnsEverySubVenueSeparately()
    {
        var venue = Venue(
            new InventoryItem(1, "AK", true, true, TestOperator.SubVenue),
            new InventoryItem(2, "AK", true, true, TestOperator.OtherSubVenue));

        var result = await Handler(venue).HandleAsync();

        Assert.That(result, Has.Count.EqualTo(2));
        Assert.That(result.Select(r => r.OperatorRef), Is.EquivalentTo([TestOperator.SubVenue, TestOperator.OtherSubVenue]));
    }

    [Test]
    public async Task Handle_VenueThrows_SkipsIt()
    {
        var venue = TestOperator.Create();
        venue.Setup(m => m.GetAllInventoryAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException());

        var result = await Handler(venue).HandleAsync();

        Assert.That(result, Is.Empty);
    }

    [Test]
    public async Task Handle_OperatorFilter_ReadsOnlyThatVenue()
    {
        var tm = TestOperator.Create(OperatorId.Tm);
        tm.Setup(m => m.GetAllInventoryAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new InventoryItem(1, "AK", true, true, TestOperator.SubVenue)]);
        var steam = TestOperator.Create(OperatorId.Steam);
        steam.Setup(m => m.GetAllInventoryAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new InventoryItem(2, "AWP", true, true, TestOperator.SubVenue)]);
        var registry = TestOperator.Registry(tm.Object, steam.Object);

        var result = await Handler(registry, tm.Object, steam.Object).HandleAsync(OperatorId.Tm);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Select(r => r.MarketHashName), Is.EquivalentTo(["AK"]));
            steam.Verify(m => m.GetAllInventoryAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    [Test]
    public async Task Handle_Refresh_ReReadsThenReads()
    {
        var venue = Venue(new InventoryItem(1, "AK", true, true, TestOperator.SubVenue));

        await Handler(venue).HandleAsync(refresh: true);

        venue.Verify(m => m.RefreshAllInventoryAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Handle_Refresh_Throttled_DoesNotReReadTwiceInAWindow()
    {
        var venue = Venue(new InventoryItem(1, "AK", true, true, TestOperator.SubVenue));
        var handler = Handler(venue);

        await handler.HandleAsync(refresh: true);
        await handler.HandleAsync(refresh: true);

        venue.Verify(m => m.RefreshAllInventoryAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // The user pressing refresh forces a re-read even inside the throttle window: they can see the cache is stale and are
    // asking for fresh data on purpose.
    [Test]
    public async Task Handle_Force_ReReadsEvenWithinTheThrottleWindow()
    {
        var venue = Venue(new InventoryItem(1, "AK", true, true, TestOperator.SubVenue));
        var handler = Handler(venue);

        await handler.HandleAsync(refresh: true);
        await handler.HandleAsync(refresh: true, force: true);

        venue.Verify(m => m.RefreshAllInventoryAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Test]
    public async Task Handle_Refresh_FailsSoft_StillReturnsTheRead()
    {
        var venue = Venue(new InventoryItem(1, "AK", true, true, TestOperator.SubVenue));
        venue.Setup(m => m.RefreshAllInventoryAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException());

        var result = await Handler(venue).HandleAsync(refresh: true);

        Assert.That(result.Select(r => r.MarketHashName), Is.EquivalentTo(["AK"]));
    }
}