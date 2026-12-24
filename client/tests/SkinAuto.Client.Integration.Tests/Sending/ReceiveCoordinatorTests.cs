using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Sending;

public class ReceiveCoordinatorTests
{
    private const ulong Seller = 76561198000000002UL;
    private const long Copy = 48563057356L;

    private Mock<ISteamConfirmations> _confirmations = null!;
    private Mock<ISteamTradeOffers> _offers = null!;
    private Mock<ITestVenue> _venue = null!;
    private Mock<IConfirmationSendPolicy> _policy = null!;
    private List<PurchaseLog> _purchases = null!;
    private List<TradeLog> _logged = null!;
    private SettledPurchases _settled = null!;

    [SetUp]
    public void SetUp()
    {
        _confirmations = new Mock<ISteamConfirmations>();
        _confirmations.Setup(c => c.IsReadyAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _offers = new Mock<ISteamTradeOffers>();
        _offers.Setup(o => o.AcceptAsync(It.IsAny<IncomingOffer>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _venue = TestVenue.Create();
        _policy = new Mock<IConfirmationSendPolicy>();
        _purchases = [Purchase()];
        _logged = [];
        _settled = new SettledPurchases();
    }

    private ReceiveCoordinator Build()
    {
        var purchases = new Mock<IPurchaseLogStore>();
        purchases.Setup(p => p.ListRecentAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => _purchases);
        var store = new Mock<ITradeLogStore>();
        store.Setup(s => s.UpsertAsync(It.IsAny<TradeLog>(), It.IsAny<CancellationToken>()))
            .Callback<TradeLog, CancellationToken>((log, _) => _logged.Add(log))
            .Returns(Task.CompletedTask);
        return new ReceiveCoordinator(
            _confirmations.Object,
            _offers.Object,
            TestVenue.Registry(_venue.Object),
            _policy.Object,
            purchases.Object,
            store.Object,
            _settled,
            NullLogger<ReceiveCoordinator>.Instance);
    }

    private static PurchaseLog Purchase(
        string reference = "cid-1", string status = PurchaseStatus.Purchased, TimeSpan? age = null) => new()
        {
            Operator = OperatorId.Tm,
            OperatorRef = "Cs2",
            MarketHashName = "P250 | Sand Dune (Field-Tested)",
            CustomId = reference,
            Status = status,
            Timestamp = DateTimeOffset.UtcNow - (age ?? TimeSpan.FromMinutes(2)),
        };

    private void VenueSays(string stage = "1", string tradeId = "6001", long? asset = Copy) =>
        _venue.Setup(v => v.GetPurchaseAsync(It.IsAny<ItemRef>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BuyInfo(stage, 0.03m, tradeId, asset));

    private void SteamShows(bool active = true, int giving = 0, long delivers = Copy) =>
        _offers.Setup(o => o.FindAsync(new TradeOfferId("6001"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IncomingOffer(new TradeOfferId("6001"), SteamAccount.FromEither(Seller), active, false, giving, [delivers]));

    private void VerifyNotAccepted() =>
        _offers.Verify(o => o.AcceptAsync(It.IsAny<IncomingOffer>(), It.IsAny<CancellationToken>()), Times.Never);

    [Test]
    public async Task OfferTheVenueNamesForAPurchase_DeliveringTheBoughtCopy_IsAcceptedAndLogged()
    {
        VenueSays();
        SteamShows();

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            _offers.Verify(o => o.AcceptAsync(It.Is<IncomingOffer>(x => x.Id.Value == "6001"), It.IsAny<CancellationToken>()), Times.Once);
            Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Confirmed));
            Assert.That(_logged.Single().Direction, Is.EqualTo("in"));
            Assert.That(_logged.Single().Resolution, Is.EqualTo(TradeResolution.Auto));
            Assert.That(_logged.Single().Operator, Is.EqualTo(OperatorId.Tm));
        }
    }

    [Test]
    public async Task AcceptedPurchase_IsNotAskedAboutAgain()
    {
        VenueSays();
        SteamShows();

        await Build().RunAsync();
        await Build().RunAsync();

        _venue.Verify(v => v.GetPurchaseAsync(It.IsAny<ItemRef>(), "cid-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task OfferAskingUsToGiveAnItem_IsNeverAccepted_AndIsLoggedForTheUser()
    {
        VenueSays();
        SteamShows(giving: 1);

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            VerifyNotAccepted();
            Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Failed));
        }
    }

    [Test]
    public async Task OfferDeliveringADifferentCopyThanTheOneBought_IsNeverAccepted()
    {
        VenueSays();
        SteamShows(delivers: 111L);

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            VerifyNotAccepted();
            Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Failed));
        }
    }

    [Test]
    public async Task SellerYetToSend_IsAskedAgainNextPass()
    {
        VenueSays(stage: "1", tradeId: "0");

        await Build().RunAsync();
        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            _offers.Verify(o => o.FindAsync(It.IsAny<TradeOfferId>(), It.IsAny<CancellationToken>()), Times.Never);
            _venue.Verify(v => v.GetPurchaseAsync(It.IsAny<ItemRef>(), "cid-1", It.IsAny<CancellationToken>()), Times.Exactly(2));
        }
    }

    [Test]
    public async Task TimedOutPurchase_IsSettledAndNotAskedAgain()
    {
        VenueSays(stage: "5", tradeId: "0");

        await Build().RunAsync();
        await Build().RunAsync();

        _venue.Verify(v => v.GetPurchaseAsync(It.IsAny<ItemRef>(), "cid-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestCase(PurchaseStatus.Failed, 2)]
    [TestCase(PurchaseStatus.Purchased, 45)]
    public async Task FailedOrOldPurchase_IsNotLookedAt(string status, int minutesAgo)
    {
        _purchases = [Purchase(status: status, age: TimeSpan.FromMinutes(minutesAgo))];

        await Build().RunAsync();

        _venue.Verify(v => v.GetPurchaseAsync(It.IsAny<ItemRef>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task WithoutAutoConfirm_NothingIsLookedAt()
    {
        _confirmations.Setup(c => c.IsReadyAsync(It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await Build().RunAsync();

        _venue.Verify(v => v.GetPurchaseAsync(It.IsAny<ItemRef>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task DryRun_LooksButDoesNotAccept()
    {
        _policy.SetupGet(p => p.DryRun).Returns(true);
        VenueSays();
        SteamShows();

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            VerifyNotAccepted();
            Assert.That(_logged, Is.Empty);
        }
    }

    [Test]
    public async Task InactiveOffer_IsNeitherAcceptedNorLogged()
    {
        VenueSays();
        SteamShows(active: false);

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            VerifyNotAccepted();
            Assert.That(_logged, Is.Empty);
        }
    }

    [Test]
    public async Task RefusedAccept_IsRetriedNextPass()
    {
        VenueSays();
        SteamShows();
        _offers.Setup(o => o.AcceptAsync(It.IsAny<IncomingOffer>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await Build().RunAsync();
        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            _offers.Verify(o => o.AcceptAsync(It.IsAny<IncomingOffer>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
            Assert.That(_logged, Is.Empty);
        }
    }

    [Test]
    public async Task OnePurchaseThrowing_DoesNotStopTheNext()
    {
        _purchases = [Purchase("cid-1"), Purchase("cid-2")];
        _venue.Setup(v => v.GetPurchaseAsync(It.IsAny<ItemRef>(), "cid-1", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("market is down"));
        _venue.Setup(v => v.GetPurchaseAsync(It.IsAny<ItemRef>(), "cid-2", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BuyInfo("2", 0.03m, "6001", Copy));
        SteamShows();

        await Build().RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Confirmed));
    }

    // A buy-order fill was placed without a reference of ours, so it was looked up by one market.com never knew - measured
    // live 2026-10-04, every such purchase lapsed back into a refund. It is asked for by its own item id instead, and from
    // there takes the same accept path as a direct buy.
    private const long FillItemId = 11883820654L;

    private static PurchaseLog Fill() => PurchaseLog.CreateFill(
        new ItemKey(OperatorId.Tm, "AUG | Sweeper (Minimal Wear)", "Cs2"), 0.024m, Currency.Usd, FillItemId, DateTimeOffset.UtcNow.AddMinutes(-1));

    private void VenueSaysFill(string stage = "1", string? tradeId = "6001") =>
        _venue.Setup(v => v.GetFillDeliveryAsync(It.IsAny<ItemRef>(), FillItemId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BuyInfo(stage, 24m, tradeId, Copy));

    [Test]
    public async Task OrderFill_IsAskedForByItsItemId_AndItsOfferIsAccepted()
    {
        _purchases = [Fill()];
        VenueSaysFill();
        SteamShows();

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            _offers.Verify(o => o.AcceptAsync(It.Is<IncomingOffer>(x => x.Id.Value == "6001"), It.IsAny<CancellationToken>()), Times.Once);
            _venue.Verify(v => v.GetPurchaseAsync(It.IsAny<ItemRef>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Confirmed));
        }
    }

    // The exact-copy check that guards a direct buy guards a fill too: an offer handing over some other copy is refused.
    [Test]
    public async Task OrderFill_OfferNotDeliveringItsCopy_IsNotAccepted()
    {
        _purchases = [Fill()];
        VenueSaysFill();
        SteamShows(delivers: 99L);

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            VerifyNotAccepted();
            Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Failed));
        }
    }

    [Test]
    public async Task OrderFill_SellerNotSentYet_IsAskedAgainNextPass()
    {
        _purchases = [Fill()];
        VenueSaysFill(tradeId: null);

        await Build().RunAsync();
        await Build().RunAsync();

        _venue.Verify(v => v.GetFillDeliveryAsync(It.IsAny<ItemRef>(), FillItemId, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Test]
    public async Task OrderFill_TheMarketHasClosed_IsSettledWithoutAskingSteam()
    {
        _purchases = [Fill()];
        VenueSaysFill("5", tradeId: null);

        await Build().RunAsync();
        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            _offers.Verify(o => o.FindAsync(It.IsAny<TradeOfferId>(), It.IsAny<CancellationToken>()), Times.Never);
            _venue.Verify(v => v.GetFillDeliveryAsync(It.IsAny<ItemRef>(), FillItemId, It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}