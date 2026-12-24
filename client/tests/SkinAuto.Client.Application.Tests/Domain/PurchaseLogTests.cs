using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Tests.Domain;

public class PurchaseLogTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;

    [Test]
    public void IsMainActivity_CoversWhatAUserMustSeeWithoutVerboseLogging()
    {
        Assert.That(PurchaseLog.IsMainActivity(PurchaseStatus.Purchased), Is.True);
        Assert.That(PurchaseLog.IsMainActivity(PurchaseStatus.Failed), Is.True);
        Assert.That(PurchaseLog.IsMainActivity(PurchaseStatus.VenueFailing), Is.False);
        Assert.That(PurchaseLog.IsMainActivity(PurchaseStatus.Bid), Is.False);
        Assert.That(PurchaseLog.IsMainActivity(PurchaseStatus.OrderRemoved), Is.False);
        Assert.That(PurchaseLog.IsMainActivity(PurchaseStatus.OrdersCleared), Is.False);
        Assert.That(PurchaseLog.IsMainActivity(PurchaseStatus.BuyingStarted), Is.False);
    }

    [Test]
    public void CreateOrdersCleared_CarriesCount()
    {
        var log = PurchaseLog.CreateOrdersCleared(OperatorId.Tm, 7, Now);

        Assert.That(log.Status, Is.EqualTo(PurchaseStatus.OrdersCleared));
        Assert.That(log.Count, Is.EqualTo(7));
    }

    // Presence is per market account, so the row has to name the venue - a bare system row leaves the user guessing
    // which of them came online. The item field stays empty: a venue row with something item-shaped there is resolved
    // as an item.
    [Test]
    public void CreateVenuePresence_NamesTheVenueAndCarriesNoItem()
    {
        var log = PurchaseLog.CreateVenuePresence(OperatorId.Tm, PurchaseStatus.WentOnline, Now);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(log.Operator, Is.EqualTo(OperatorId.Tm));
            Assert.That(log.Status, Is.EqualTo(PurchaseStatus.WentOnline));
            Assert.That(log.MarketHashName, Is.Empty);
        }
    }

    [Test]
    public void CreateSystem_SetsStatusAndNoItem()
    {
        var log = PurchaseLog.CreateSystem(PurchaseStatus.BuyingStarted, Now);

        Assert.That(log.Status, Is.EqualTo(PurchaseStatus.BuyingStarted));
        Assert.That(log.MarketHashName, Is.Empty);
    }

    private static readonly ItemKey Item = new(OperatorId.Tm, "AK-47 | Redline (Field-Tested)", "730_1");

    private static IEnumerable<TestCaseData> ItemRows()
    {
        yield return Row(PurchaseLog.Create(Item, 5m, Currency.Usd, "custom-1", PurchaseStatus.Purchased, Now), PurchaseStatus.Purchased, "custom-1");
        yield return Row(PurchaseLog.CreateOrderRemoved(Item, 5m, Currency.Usd, Now), PurchaseStatus.OrderRemoved, "removed-");
        yield return Row(PurchaseLog.CreateSaleListed(Item, 5m, Currency.Usd, Now), PurchaseStatus.SaleListed, "list-");
        yield return Row(PurchaseLog.CreateSaleRepriced(Item, 5m, Currency.Usd, Now), PurchaseStatus.SaleRepriced, "reprice-");
        yield return Row(PurchaseLog.CreateSaleRemoved(Item, 5m, Currency.Usd, Now), PurchaseStatus.SaleRemoved, "unlist-");
        yield return Row(PurchaseLog.CreateBid(Item, 5m, Currency.Usd, Now, dryRun: false), PurchaseStatus.Bid, "bid-");
        yield return Row(PurchaseLog.CreateBid(Item, 5m, Currency.Usd, Now, dryRun: true), PurchaseStatus.DryRunBid, "bid-");
    }

    private static TestCaseData Row(PurchaseLog log, string status, string customId) =>
        new TestCaseData(log, status, customId).SetArgDisplayNames(status, "log", customId.TrimEnd('-'));

    [TestCaseSource(nameof(ItemRows))]
    public void ItemRows_CarryTheItemPriceAndCurrency_UnderTheirOwnStatus(PurchaseLog log, string status, string customId)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(log.Status, Is.EqualTo(status));
            Assert.That(log.CustomId, Does.StartWith(customId));
            Assert.That(log.Operator, Is.EqualTo(OperatorId.Tm));
            Assert.That(log.OperatorRef, Is.EqualTo("730_1"));
            Assert.That(log.MarketHashName, Is.EqualTo(Item.MarketHashName));
            Assert.That(log.Price, Is.EqualTo(5m));
            Assert.That(log.Currency, Is.EqualTo(Currency.Usd));
            Assert.That(log.Timestamp, Is.EqualTo(Now));
            Assert.That(log.MarketItemId, Is.Null);
        }
    }

    // The market item id is what dedupes a fill or a sale across polls, so it has to be in the custom id too.
    [Test]
    public void CreateFill_AndCreateSold_AreKeyedByTheMarketItem()
    {
        var fill = PurchaseLog.CreateFill(Item, 5m, Currency.Usd, 42, Now);
        var sold = PurchaseLog.CreateSold(Item, 7m, Currency.Eur, 43, Now);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((fill.Status, fill.CustomId, fill.MarketItemId), Is.EqualTo((PurchaseStatus.Purchased, "order-42", (long?)42)));
            Assert.That((sold.Status, sold.CustomId, sold.MarketItemId), Is.EqualTo((PurchaseStatus.Sold, "sold-43", (long?)43)));
            Assert.That(sold.Currency, Is.EqualTo(Currency.Eur));
        }
    }

    [Test]
    public void CreateVenueFailing_PutsTheReasonInStage_NotInTheItem()
    {
        var log = PurchaseLog.CreateVenueFailing(OperatorId.Tm, "HTTP 503", Now);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(log.Status, Is.EqualTo(PurchaseStatus.VenueFailing));
            Assert.That(log.Stage, Is.EqualTo("HTTP 503"));
            Assert.That(log.MarketHashName, Is.Empty);
            Assert.That(log.Currency, Is.Null);
        }
    }

    [Test]
    public void CreateVenueRecovered_AndSalesCleared_AreVenueRows()
    {
        var recovered = PurchaseLog.CreateVenueRecovered(OperatorId.Steam, Now);
        var cleared = PurchaseLog.CreateSalesCleared(OperatorId.Tm, 3, Now);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((recovered.Operator, recovered.Status, recovered.MarketHashName), Is.EqualTo(((OperatorId?)OperatorId.Steam, PurchaseStatus.VenueRecovered, "")));
            Assert.That((cleared.Operator, cleared.Status, cleared.Count), Is.EqualTo(((OperatorId?)OperatorId.Tm, PurchaseStatus.SalesCleared, (int?)3)));
        }
    }

    [Test]
    public void CreateSystem_BelongsToNoVenue_AndCarriesItsDetail()
    {
        var log = PurchaseLog.CreateSystem(PurchaseStatus.UpdateAvailable, Now, "1.2.3");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(log.Operator, Is.Null);
            Assert.That(log.MarketHashName, Is.EqualTo("1.2.3"));
            Assert.That(log.CustomId, Does.StartWith("sys-"));
        }
    }

    [Test]
    public void EveryFactory_MintsAUniqueId_AndCustomId()
    {
        var a = PurchaseLog.CreateSaleListed(Item, 5m, Currency.Usd, Now);
        var b = PurchaseLog.CreateSaleListed(Item, 5m, Currency.Usd, Now);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(a.Id, Is.Not.EqualTo(b.Id));
            Assert.That(a.CustomId, Is.Not.EqualTo(b.CustomId));
        }
    }

    [TestCase(PurchaseStatus.Purchased, true)]
    [TestCase(PurchaseStatus.Sold, true)]
    [TestCase(PurchaseStatus.Unconfirmed, false)]
    [TestCase(PurchaseStatus.Bid, false)]
    [TestCase(PurchaseStatus.DryRunBid, false)]
    [TestCase(PurchaseStatus.DryRun, false)]
    [TestCase(PurchaseStatus.SaleListed, false)]
    [TestCase(PurchaseStatus.Failed, false)]
    public void AffectsBalance_OnlyWhenMoneyMoved(string status, bool affects)
    {
        Assert.That(PurchaseLog.AffectsBalance(status), Is.EqualTo(affects));
    }

    [TestCase(PurchaseStatus.Unconfirmed, true)]
    [TestCase(PurchaseStatus.Sold, true)]
    [TestCase(PurchaseStatus.SaleListed, false)]
    [TestCase(PurchaseStatus.WentOnline, false)]
    [TestCase(PurchaseStatus.VenueRecovered, false)]
    public void IsMainActivity_SoldAndUnconfirmed_AreShownWithoutVerbose(string status, bool main)
    {
        Assert.That(PurchaseLog.IsMainActivity(status), Is.EqualTo(main));
    }

    [Test]
    public void Unconfirmed_SettlesEitherWay()
    {
        var confirmed = PurchaseLog.Create(Item, 5m, Currency.Usd, "c1", PurchaseStatus.Unconfirmed, Now);
        var failed = PurchaseLog.Create(Item, 5m, Currency.Usd, "c2", PurchaseStatus.Unconfirmed, Now);
        var wasUnconfirmed = confirmed.IsUnconfirmed;

        confirmed.ConfirmPurchase("trade_pending");
        failed.FailUnconfirmed();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(wasUnconfirmed, Is.True);
            Assert.That((confirmed.Status, confirmed.Stage, confirmed.IsUnconfirmed), Is.EqualTo((PurchaseStatus.Purchased, "trade_pending", false)));
            Assert.That(failed.Status, Is.EqualTo(PurchaseStatus.Failed));
        }
    }
}