using Microsoft.Extensions.Logging.Abstractions;
using Moq;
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

public class BuyCoordinatorTests
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";
    private const string DopplerHash = "Glock-18 | Gamma Doppler (Field-Tested)";

    private static readonly ItemRef Ref = new(Hash, null, TestOperator.SubVenue);

    private static readonly ItemRef DopplerRef = new(DopplerHash, "phase3", TestOperator.SubVenue);

    [Test]
    public async Task Match_Live_BuysLogsPurchasedAndCountsDown()
    {
        var item = Item(Hash, null, quantity: 1);
        var venue = Venue();
        venue.Setup(m => m.BuyAsync(Ref, 12m, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BuyResult(true, "buy-id", null));
        var purchases = new Mock<IPurchaseLogStore>();
        var watchItems = BuyItems(item);
        var coordinator = Coordinator(watchItems.Object, venue, purchases.Object, dryRun: false, running: true);

        await coordinator.OnListingAsync(new FeedListing(OperatorId.Tm, Ref, 8m, Currency.Usd));

        venue.Verify(m => m.BuyAsync(Ref, 12m, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.Status == PurchaseStatus.Purchased && l.OperatorRef == TestOperator.SubVenue), It.IsAny<CancellationToken>()), Times.Once);
        watchItems.Verify(w => w.UpdateAsync(item, It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(item.Quantity, Is.EqualTo(0));
        Assert.That(item.IsActive, Is.False);
    }

    [Test]
    public async Task Match_Live_PassesOneReferenceToBothTheVenueAndTheLog()
    {
        var item = Item(Hash, null, quantity: 1);
        var venue = Venue();
        var sent = new List<string>();
        venue.Setup(m => m.BuyAsync(Ref, 12m, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((ItemRef _, decimal _, string reference, CancellationToken _) => sent.Add(reference))
            .ReturnsAsync(new BuyResult(true, "buy-id", null));
        var logged = new List<string>();
        var purchases = new Mock<IPurchaseLogStore>();
        purchases.Setup(p => p.AddAsync(It.IsAny<PurchaseLog>(), It.IsAny<CancellationToken>()))
            .Callback((PurchaseLog log, CancellationToken _) => logged.Add(log.CustomId));
        var coordinator = Coordinator(BuyItems(item).Object, venue, purchases.Object, dryRun: false, running: true);

        await coordinator.OnListingAsync(new FeedListing(OperatorId.Tm, Ref, 8m, Currency.Usd));

        Assert.That(sent, Has.Count.EqualTo(1));
        Assert.That(logged, Is.EqualTo(sent));
    }

    [Test]
    public async Task Match_Live_MultipleQuantity_StaysActiveAfterFirstBuy()
    {
        var item = Item(Hash, null, quantity: 3);
        var venue = Venue();
        venue.Setup(m => m.BuyAsync(Ref, 12m, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BuyResult(true, "buy-id", null));
        var coordinator = Coordinator(BuyItems(item).Object, venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, running: true);

        await coordinator.OnListingAsync(new FeedListing(OperatorId.Tm, Ref, 8m, Currency.Usd));

        Assert.That(item.Quantity, Is.EqualTo(2));
        Assert.That(item.IsActive, Is.True);
    }

    [Test]
    public async Task VariantItem_ResolvesTheNamedOffer_AndBuysThatOne()
    {
        var item = Item(DopplerHash, "phase3", quantity: 1, name: "Glock");
        var venue = Venue();
        venue.Setup(m => m.GetCheapestAsync(DopplerRef, It.IsAny<CancellationToken>())).ReturnsAsync(new CheapestOffer(9m, "listing-42"));
        venue.Setup(m => m.BuyOfferAsync(DopplerRef, "listing-42", 9m, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BuyResult(true, "buy-id", null));
        var coordinator = Coordinator(BuyItems(item).Object, venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, running: true);

        await coordinator.OnListingAsync(new FeedListing(OperatorId.Tm, DopplerRef, 50m, Currency.Usd));

        venue.Verify(m => m.BuyOfferAsync(DopplerRef, "listing-42", 9m, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        venue.Verify(m => m.BuyAsync(It.IsAny<ItemRef>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.That(item.IsActive, Is.False);
    }

    [Test]
    public async Task VariantItem_NothingOnSale_DoesNotBuy()
    {
        var item = Item(DopplerHash, "phase3", quantity: 1, name: "Glock");
        var venue = Venue();
        venue.Setup(m => m.GetCheapestAsync(It.IsAny<ItemRef>(), It.IsAny<CancellationToken>())).ReturnsAsync((CheapestOffer?)null);
        var coordinator = Coordinator(BuyItems(item).Object, venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, running: true);

        await coordinator.OnListingAsync(new FeedListing(OperatorId.Tm, DopplerRef, 50m, Currency.Usd));

        venue.Verify(m => m.BuyOfferAsync(It.IsAny<ItemRef>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task ColdEvaluation_WithoutAFeedPrice_AsksTheVenue()
    {
        var item = Item(Hash, null, quantity: 1);
        var venue = Venue();
        venue.Setup(m => m.GetCheapestAsync(Ref, It.IsAny<CancellationToken>())).ReturnsAsync(new CheapestOffer(8m, null));
        venue.Setup(m => m.BuyAsync(Ref, 12m, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BuyResult(true, "buy-id", null));
        var coordinator = Coordinator(BuyItems(item).Object, venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, running: true);

        await coordinator.EvaluateAsync(item);

        venue.Verify(m => m.GetCheapestAsync(Ref, It.IsAny<CancellationToken>()), Times.Once);
        venue.Verify(m => m.BuyAsync(Ref, 12m, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Match_DryRun_LogsDryRunAndDoesNotBuy()
    {
        var item = Item(Hash, null, quantity: 1);
        var venue = Venue();
        var purchases = new Mock<IPurchaseLogStore>();
        var coordinator = Coordinator(BuyItems(item).Object, venue, purchases.Object, dryRun: true, running: true);

        await coordinator.OnListingAsync(new FeedListing(OperatorId.Tm, Ref, 8m, Currency.Usd));

        venue.Verify(m => m.BuyAsync(It.IsAny<ItemRef>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.Status == PurchaseStatus.DryRun), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task BuyFails_LogsFailedAndKeepsItemEnabled()
    {
        var item = Item(Hash, null, quantity: 1);
        var venue = Venue();
        venue.Setup(m => m.BuyAsync(Ref, 12m, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BuyResult(false, null, "insufficient funds"));
        var purchases = new Mock<IPurchaseLogStore>();
        var watchItems = BuyItems(item);
        var coordinator = Coordinator(watchItems.Object, venue, purchases.Object, dryRun: false, running: true);

        await coordinator.OnListingAsync(new FeedListing(OperatorId.Tm, Ref, 8m, Currency.Usd));

        purchases.Verify(p => p.AddAsync(It.Is<PurchaseLog>(l => l.Status == PurchaseStatus.Failed), It.IsAny<CancellationToken>()), Times.Once);
        watchItems.Verify(w => w.UpdateAsync(It.IsAny<BuyItem>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.That(item.Enabled, Is.True);
    }

    [Test]
    public async Task NotRunning_DoesNothing()
    {
        var watchItems = new Mock<IBuyItemStore>();
        var coordinator = Coordinator(watchItems.Object, Venue(), Mock.Of<IPurchaseLogStore>(), dryRun: false, running: false);

        await coordinator.OnListingAsync(new FeedListing(OperatorId.Tm, Ref, 8m, Currency.Usd));

        watchItems.Verify(w => w.FindCandidatesAsync(It.IsAny<ItemKey>(), It.IsAny<CancellationToken>()), Times.Never);
    }
    [Test]
    public async Task PriceAboveEntry_DoesNotBuy()
    {
        var item = Item(Hash, null, quantity: 1);
        var venue = Venue();
        var coordinator = Coordinator(BuyItems(item).Object, venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, running: true);

        await coordinator.OnListingAsync(new FeedListing(OperatorId.Tm, Ref, 15m, Currency.Usd));

        venue.Verify(m => m.BuyAsync(It.IsAny<ItemRef>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task MismatchedCurrency_DoesNotBuy()
    {
        var item = BuyItem.Create(TestOperator.Rules(), TestOperator.SubVenue, "AK", Hash, null, null, Currency.Rub, 10m, 12m, true, false, 0.1m, 1, true, null);
        var venue = Venue();
        var coordinator = Coordinator(BuyItems(item).Object, venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, running: true);

        await coordinator.OnListingAsync(new FeedListing(OperatorId.Tm, Ref, 8m, Currency.Usd));

        venue.Verify(m => m.BuyAsync(It.IsAny<ItemRef>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // One feed connection serves every profile and a venue names its channels after a currency, so a frame can arrive
    // priced in a currency this profile does not trade in. Taking that number at face value buys at an exchange rate.
    [Test]
    public async Task ListingFromAnotherCurrencysChannel_IsNotActedOn()
    {
        var item = Item(Hash, null, quantity: 1);
        var venue = Venue();
        var coordinator = Coordinator(BuyItems(item).Object, venue, Mock.Of<IPurchaseLogStore>(), dryRun: false, running: true);

        await coordinator.OnListingAsync(new FeedListing(OperatorId.Tm, Ref, 8m, Currency.Rub));

        venue.Verify(m => m.BuyAsync(It.IsAny<ItemRef>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static BuyItem Item(string hash, string? phase, int quantity, string name = "AK") =>
        BuyItem.Create(TestOperator.Rules(), TestOperator.SubVenue, name, hash, phase, null, Currency.Usd, 10m, 12m, true, false, 0.1m, quantity, true, null);

    private static Mock<ITestOperator> Venue() => TestOperator.Create();

    private static Mock<IBuyItemStore> BuyItems(params BuyItem[] items)
    {
        var store = new Mock<IBuyItemStore>();
        store.Setup(s => s.FindCandidatesAsync(It.IsAny<ItemKey>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([.. items]);
        store.Setup(s => s.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => items.FirstOrDefault(i => i.Id == id));
        return store;
    }

    private static BuyCoordinator Coordinator(
        IBuyItemStore watchItems,
        Mock<ITestOperator> venue,
        IPurchaseLogStore purchases,
        bool dryRun,
        bool running)
    {
        var policy = new Mock<IBuyExecutionPolicy>();
        policy.SetupGet(p => p.DryRun).Returns(dryRun);

        var botState = new Mock<IBotState>();
        botState.SetupGet(b => b.Current).Returns(new BotStatus(running, false, null));

        var confirmations = new Mock<ISteamConfirmations>();
        confirmations.Setup(c => c.IsReadyAsync(It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var notifications = new TradeNotifier(new NullDesktopNotifier(), confirmations.Object, NotificationSettings(), TestProfiles.Only(), NullLogger<TradeNotifier>.Instance);

        return new BuyCoordinator(watchItems, TestOperator.Registry(venue.Object), purchases, policy.Object, botState.Object, TestCurrencySync.Confirmed(), new BuyGate(), notifications, NullLogger<BuyCoordinator>.Instance);
    }

    private static ISettingsStore NotificationSettings()
    {
        var domain = new SkinAuto.Client.Domain.Settings();
        var store = new Mock<ISettingsStore>();
        store.Setup(s => s.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(domain);
        return store.Object;
    }
}