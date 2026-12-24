using Microsoft.Extensions.DependencyInjection;
using Moq;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Tests.Bot.Coordinators;

public class InventorySyncTests
{
    private static readonly IReadOnlyCollection<ItemRef> InPlay = [new ItemRef("AK", null, TestOperator.SubVenue)];

    private static Mock<ITestOperator> Venue()
    {
        var venue = TestOperator.Create();
        venue.Setup(m => m.GetInventoryAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new InventoryItem(1, "AK", true)]);
        return venue;
    }

    private static InventorySync SyncFor(Mock<ITestOperator> venue) => SyncFor(TestOperator.Registry(venue.Object));

    private static InventorySync SyncFor(IOperatorRegistry operators)
    {
        var provider = new Mock<IServiceProvider>();
        provider.Setup(p => p.GetService(typeof(IOperatorRegistry))).Returns(operators);
        var scope = new Mock<IServiceScope>();
        scope.SetupGet(s => s.ServiceProvider).Returns(provider.Object);
        var factory = new Mock<IServiceScopeFactory>();
        factory.Setup(f => f.CreateScope()).Returns(scope.Object);
        return new InventorySync(factory.Object);
    }

    [Test]
    public async Task Refresh_CachesInventory_AndReSyncsOnFirstCall()
    {
        var venue = Venue();
        var sync = SyncFor(venue);

        await sync.RefreshAsync(OperatorId.Tm, InPlay);

        Assert.That(sync.Cached(OperatorId.Tm), Has.Count.EqualTo(1));
        venue.Verify(m => m.RefreshInventoryAsync(InPlay, It.IsAny<CancellationToken>()), Times.Once);
    }

    // The costly re-read (update-inventory) is paced, but the cheap read runs every pass: a mirror that had not settled
    // on the first pass - market.com takes 10-20s - is then picked up on the next, rather than frozen out for the whole
    // re-read interval. That freeze is what stopped a freshly deposited item from ever being listed inside a run.
    [Test]
    public async Task Refresh_WithinInterval_ReReadsOnceButKeepsReadingTheMirror()
    {
        var venue = Venue();
        var sync = SyncFor(venue);

        await sync.RefreshAsync(OperatorId.Tm, InPlay);
        await sync.RefreshAsync(OperatorId.Tm, InPlay);

        venue.Verify(m => m.RefreshInventoryAsync(InPlay, It.IsAny<CancellationToken>()), Times.Once);
        venue.Verify(m => m.GetInventoryAsync(InPlay, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Test]
    public void Cached_UnknownOperator_IsEmpty()
    {
        var sync = SyncFor(Venue());

        Assert.That(sync.Cached(OperatorId.Tm), Is.Empty);
    }

    [Test]
    public async Task Refresh_OperatorWithoutInventory_LeavesItUnsynced()
    {
        var walletless = new Mock<IWalletlessOperator>();
        walletless.SetupGet(o => o.Id).Returns(OperatorId.Tm);
        walletless.SetupGet(o => o.Rules).Returns(TestOperator.Rules());
        var sync = SyncFor(TestOperator.Registry(walletless.Object));

        await sync.RefreshAsync(OperatorId.Tm, InPlay);

        Assert.That(sync.HasSynced(OperatorId.Tm), Is.False);
    }
}