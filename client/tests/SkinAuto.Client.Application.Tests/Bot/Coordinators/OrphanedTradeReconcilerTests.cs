using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Accounts;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Tests.Bot.Coordinators;

public class OrphanedTradeReconcilerTests
{
    private static BuyItem Buy(string hash) =>
        BuyItem.Create(TestOperator.Rules(), TestOperator.SubVenue, null, hash, null, null, Currency.Usd, 5m, 10m, true, false, 0.1m, 1, false, null);

    private static SellItem Sell(string hash) =>
        SellItem.Create(TestOperator.Rules(), TestOperator.SubVenue, "n", hash, null, null, Currency.Usd, 12m, 10m, true, false, 0.1m, 1);

    private static OrphanedTradeReconciler Reconciler(
        Mock<ITestOperator> venue, IReadOnlyList<BuyItem> bids, IReadOnlyList<SellItem> sells,
        Profile? profile = null, RestingTradeCoverage? coverage = null) =>
        Reconciler([venue], bids, sells, profile, coverage);

    private static OrphanedTradeReconciler Reconciler(
        IReadOnlyList<Mock<ITestOperator>> venues, IReadOnlyList<BuyItem> bids, IReadOnlyList<SellItem> sells,
        Profile? profile = null, RestingTradeCoverage? coverage = null)
    {
        var buyStore = new Mock<IBuyItemStore>();
        buyStore.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(bids);
        var sellStore = new Mock<ISellItemStore>();
        sellStore.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(sells);
        return new OrphanedTradeReconciler(
            buyStore.Object,
            sellStore.Object,
            TestOperator.Registry([.. venues.Select(v => v.Object)]),
            TestProfiles.Clearance(profile ?? TestProfiles.NewProfile(tradesCleared: false)),
            coverage ?? new RestingTradeCoverage(),
            NullLogger<OrphanedTradeReconciler>.Instance);
    }

    [Test]
    public async Task Reconcile_CancelsRestingOrdersAndListings_ForConfiguredItems()
    {
        var venue = TestOperator.Create();

        await Reconciler(venue, [Buy("AK")], [Sell("AWP")]).ReconcileAsync();

        using (Assert.EnterMultipleScope())
        {
            venue.Verify(m => m.CancelAllOrdersAsync(
                It.Is<IReadOnlyCollection<ItemRef>>(r => r.Any(x => x.MarketHashName == "AK")), It.IsAny<CancellationToken>()), Times.Once);
            venue.Verify(m => m.RemoveAllAsync(
                It.Is<IReadOnlyCollection<ItemRef>>(r => r.Any(x => x.MarketHashName == "AWP")), It.IsAny<CancellationToken>()), Times.Once);
        }
    }

    // Nothing configured means nothing the bot could have placed, so no cancel-all fires - a venue with only the user's
    // own manual listings is left untouched.
    [Test]
    public async Task Reconcile_WithNoConfiguredItems_TouchesNothing()
    {
        var venue = TestOperator.Create();

        await Reconciler(venue, [], []).ReconcileAsync();

        using (Assert.EnterMultipleScope())
        {
            venue.Verify(m => m.CancelAllOrdersAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()), Times.Never);
            venue.Verify(m => m.RemoveAllAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    // A venue unreachable at startup is left to the ordinary passes; it must not stop the next venue being cleaned.
    [Test]
    public async Task Reconcile_WhenOneVenueThrows_StillCleansTheNext()
    {
        var broken = TestOperator.Create(OperatorId.Tm);
        broken.Setup(m => m.RemoveAllAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException());
        var healthy = TestOperator.Create(OperatorId.Steam);
        var steamSell = SellItem.Create(TestOperator.Rules(OperatorId.Steam), null, "n", "M4", null, null, Currency.Usd, 12m, 10m, true, false, 0.1m, 1);
        var reconciler = Reconciler([broken, healthy], [], [Sell("AWP"), steamSell]);

        await reconciler.ReconcileAsync();

        healthy.Verify(m => m.RemoveAllAsync(
            It.Is<IReadOnlyCollection<ItemRef>>(r => r.Single().MarketHashName == "M4"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Reconcile_WhenTheLastStopClearedTheProfile_SkipsTheSweepAndConfirmsCoverage()
    {
        var venue = TestOperator.Create();
        var coverage = new RestingTradeCoverage();

        await Reconciler(venue, [Buy("AK")], [Sell("AWP")], TestProfiles.NewProfile(tradesCleared: true), coverage).ReconcileAsync();

        using (Assert.EnterMultipleScope())
        {
            venue.Verify(m => m.CancelAllOrdersAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()), Times.Never);
            venue.Verify(m => m.RemoveAllAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.That(coverage.Confirmed, Is.True);
        }
    }

    [Test]
    public async Task Reconcile_WhenTheSweepLands_MarksTheProfileClearedAndConfirmsCoverage()
    {
        var profile = TestProfiles.NewProfile(tradesCleared: false);
        var coverage = new RestingTradeCoverage();

        await Reconciler(TestOperator.Create(), [Buy("AK")], [], profile, coverage).ReconcileAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(profile.TradesCleared, Is.True);
            Assert.That(coverage.Confirmed, Is.True);
        }
    }

    [Test]
    public async Task Reconcile_WhenAVenueCannotBeSwept_LeavesTheProfileForTheNextStartup()
    {
        var venue = TestOperator.Create();
        venue.Setup(m => m.CancelAllOrdersAsync(It.IsAny<IReadOnlyCollection<ItemRef>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException());
        var profile = TestProfiles.NewProfile(tradesCleared: false);
        var coverage = new RestingTradeCoverage();

        await Reconciler(venue, [Buy("AK")], [], profile, coverage).ReconcileAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(profile.TradesCleared, Is.False);
            Assert.That(coverage.Confirmed, Is.False);
        }
    }
}