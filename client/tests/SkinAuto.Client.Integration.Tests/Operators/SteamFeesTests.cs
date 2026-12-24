using SkinAuto.Client.Infrastructure.Operators.Steam;

namespace SkinAuto.Client.Integration.Tests.Operators;

// Net-to-the-user is the contract every price crossing IOperatorQuotes obeys, and on Steam the gap between that and what
// the market quotes is about 15% of net. Both numbers below were measured against the real account in the Steam Market probes.
public class SteamFeesTests
{
    // UAH: 5% Steam + 10% publisher, a 1.00 minimum per component, and a whole-unit tick.
    private static SteamFees Uah() => new(new SteamWallet(
        CurrencyId: 18,
        BalanceMinor: 24700,
        SteamFeePercent: 0.05m,
        PublisherFeePercent: 0.10m,
        FeeBaseMinor: 0,
        FeeMinimumMinor: 100,
        IncrementMinor: 100,
        MarketMinimumMinor: 100));

    // USD: same percentages, but hundredths are expressible, so nothing is rounded up to a whole dollar.
    private static SteamFees Usd() => new(new SteamWallet(
        CurrencyId: 1,
        BalanceMinor: 10000,
        SteamFeePercent: 0.05m,
        PublisherFeePercent: 0.10m,
        FeeBaseMinor: 0,
        FeeMinimumMinor: 1,
        IncrementMinor: 1,
        MarketMinimumMinor: 3));

    // Verified listing row: unPrice 19500 + unSteamFee 1000 + unPublisherFee 2000 = 22500, shown as "225 UAH".
    [Test]
    public void BuyerPays_MatchesTheRealListingRow()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Uah().FeeOn(19500), Is.EqualTo(3000));
            Assert.That(Uah().BuyerPays(19500), Is.EqualTo(22500));
        }
    }

    // Verified purchase row: paid_amount 100, steam_fee 100, publisher_fee 100 - a 1.00 item cost 3.00. Percentage-only
    // fee maths says 1.15 here, so MinProfit has to be judged against the computed fee rather than an assumed 15%.
    [Test]
    public void BuyerPays_AtTheBottomOfTheRange_IsDominatedByTheMinimum()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Uah().FeeOn(100), Is.EqualTo(200));
            Assert.That(Uah().BuyerPays(100), Is.EqualTo(300));
        }
    }

    // 195.00 * 0.05 = 9.75, which a whole-units wallet cannot express, so Steam charges 10.00.
    [Test]
    public void Components_AreRoundedToWhatTheWalletCanExpress()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Uah().FeeOn(19500), Is.EqualTo(3000));
            Assert.That(Usd().FeeOn(19500), Is.EqualTo(2925));
        }
    }

    // Twenty live listing rows off QueryListingsForItem, net -> (steam, publisher). They are here because the rule is
    // round-to-*nearest*: ceiling matched 13 of these and floor 8, and the 195.00 row above cannot tell the three apart.
    // A single fixture is how the wrong rounding shipped in the first place.
    [TestCase(112400, 5600, 11200)]
    [TestCase(115600, 5800, 11600)]
    [TestCase(115900, 5800, 11600)]
    [TestCase(116300, 5800, 11600)]
    [TestCase(117100, 5900, 11700)]
    [TestCase(117300, 5900, 11700)]
    [TestCase(119300, 6000, 11900)]
    [TestCase(119500, 6000, 12000)]
    [TestCase(120300, 6000, 12000)]
    [TestCase(121900, 6100, 12200)]
    [TestCase(122000, 6100, 12200)]
    [TestCase(124100, 6200, 12400)]
    public void FeeOn_MatchesLiveListingRows(long net, long steamFee, long publisherFee)
    {
        var fees = Uah();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fees.FeeOn(net), Is.EqualTo(steamFee + publisherFee));
            Assert.That(fees.BuyerPays(net), Is.EqualTo(net + steamFee + publisherFee));
        }
    }

    [Test]
    public void NetFrom_InvertsTheVerifiedRow() => Assert.That(Uah().NetFrom(22500), Is.EqualTo(19500));

    // The engine prices in gross, so the floor it enforces is what the cheapest listing costs a buyer - not the 1.00 the
    // seller has to receive. Handing it the net figure would let a user save a Steam rule Steam could never accept.
    [Test]
    public void GrossMinListingPrice_IsWhatTheCheapestListingCostsABuyer()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Uah().GrossMinListingPrice(), Is.EqualTo(3m));
            Assert.That(Usd().GrossMinListingPrice(), Is.EqualTo(0.05m));
        }
    }

    // What the sell UI shows beside a gross price. Display only - the pricing rules never see it - but it is the number
    // the user actually cares about, and on Steam it is far enough below what they typed to be worth stating.
    [Test]
    public void NetPayout_IsWhatASaleAtThatPriceActuallyPaysOut()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Uah().NetPayout(225m), Is.EqualTo(195m));
            Assert.That(Uah().NetPayout(3m), Is.EqualTo(1m));
        }
    }

    // Rounding makes the fee flat across a run of payouts, so a gross price usually buys a larger payout than the
    // percentages suggest. Taking the largest one that fits is what keeps a relist from asking more than it replaced.
    [Test]
    public void NetFrom_PicksTheLargestPayoutThatFits()
    {
        var fees = Uah();

        var net = fees.NetFrom(22599);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(net, Is.EqualTo(19599));
            Assert.That(fees.BuyerPays(net), Is.EqualTo(22599));
            Assert.That(fees.BuyerPays(net + 1), Is.GreaterThan(22599));
        }
    }

    [Test]
    public void NetFrom_GrossTooSmallToCoverAnyFee_IsZero() => Assert.That(Uah().NetFrom(150), Is.EqualTo(0));

    // net -> gross -> net is the identity on both wallets, which is the property the whole sell path leans on.
    [TestCase(100)]
    [TestCase(137)]
    [TestCase(19500)]
    [TestCase(100000)]
    public void RoundTrip_FromNet_IsLossless(long net)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Uah().NetFrom(Uah().BuyerPays(net)), Is.EqualTo(net));
            Assert.That(Usd().NetFrom(Usd().BuyerPays(net)), Is.EqualTo(net));
        }
    }

    // gross -> net -> gross may land below the original (the staircase skips gross prices nobody can list at), but it
    // must never land above it: that would have the bot pay more than the ask it was quoted.
    [TestCase(300)]
    [TestCase(22500)]
    [TestCase(22599)]
    [TestCase(1000000)]
    public void RoundTrip_FromGross_NeverExceedsTheQuotedPrice(long gross)
    {
        var fees = Uah();

        Assert.That(fees.BuyerPays(fees.NetFrom(gross)), Is.LessThanOrEqualTo(gross));
    }
}