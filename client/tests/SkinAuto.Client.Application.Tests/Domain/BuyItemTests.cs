using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Tests.Domain;

public class BuyItemTests
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";

    private static BuyItem Sample(decimal basePrice = 10m, decimal maxPrice = 12m, bool capped = true, decimal step = 0.1m, int quantity = 1, decimal? snipe = null, Currency? currency = null, bool undercut = false, bool snipeEnabled = true) =>
        BuyItem.Create(TestOperator.Rules(), null, "AK", Hash, null, null, currency ?? Currency.Usd, basePrice, maxPrice, capped, undercut, step, quantity, snipeEnabled, snipe);

    private static List<BookLevel> Bids(params decimal[] prices) => [.. prices.Select(p => new BookLevel(p, 1))];

    private static List<BookLevel> BidsQ(params (decimal Price, int Qty)[] levels) => [.. levels.Select(l => new BookLevel(l.Price, l.Qty))];

    [Test]
    public void SnipePrice_DefaultsToBasePrice()
    {
        var item = Sample(basePrice: 10m);

        Assert.That(item.SnipePrice, Is.EqualTo(10m));
    }

    [Test]
    public void ShouldSnipeAt_AtOrBelowSnipePrice_ReturnsTrue()
    {
        var item = Sample(basePrice: 10m, snipe: 8m);

        Assert.That(item.ShouldSnipeAt(8m), Is.True);
        Assert.That(item.ShouldSnipeAt(7m), Is.True);
    }

    [Test]
    public void ShouldSnipeAt_AboveSnipePrice_ReturnsFalse()
    {
        var item = Sample(basePrice: 10m, snipe: 8m);

        Assert.That(item.ShouldSnipeAt(9m), Is.False);
    }

    [Test]
    public void ShouldSnipeAt_QuantityExhausted_ReturnsFalse()
    {
        var item = Sample(quantity: 1);
        item.RecordFill();

        Assert.That(item.ShouldSnipeAt(1m), Is.False);
    }

    [Test]
    public void ShouldSnipeAt_UserPaused_ReturnsFalse()
    {
        var item = Sample();
        item.Edit("AK", Currency.Usd, 10m, 12m, true, false, 0.1m, 1, true, null, enabled: false);

        Assert.That(item.ShouldSnipeAt(1m), Is.False);
    }

    [Test]
    public void ShouldSnipeAt_SnipeDisabled_ReturnsFalse()
    {
        var item = Sample(basePrice: 10m, snipeEnabled: false);

        Assert.That(item.ShouldSnipeAt(1m), Is.False);
    }

    [Test]
    public void CeilingPrice_CappedIsMaxPrice_UncappedIsNull()
    {
        Assert.That(Sample(capped: true, maxPrice: 12m).CeilingPrice, Is.EqualTo(12m));
        Assert.That(Sample(capped: false, maxPrice: 12m).CeilingPrice, Is.Null);
    }

    [Test]
    public void Create_NormalizesPhase()
    {
        var item = BuyItem.Create(TestOperator.Rules(), null, "Glock", "Glock-18 | Gamma Doppler (Field-Tested)", "Phase3", null, Currency.Usd, 10m, 12m, true, false, 0.1m, 1, true, null);

        Assert.That(item.Phase, Is.EqualTo("phase3"));
    }

    [Test]
    public void Create_BasePriceNotPositive_Throws()
    {
        Assert.Throws<DomainException>(() => Sample(basePrice: 0m));
    }

    [Test]
    public void Create_MaxBelowBase_Throws()
    {
        Assert.Throws<DomainException>(() => Sample(basePrice: 10m, maxPrice: 9m));
    }

    [Test]
    public void Create_StepNotPositive_Throws()
    {
        Assert.Throws<DomainException>(() => Sample(step: 0m));
    }

    [Test]
    public void Create_NegativeQuantity_Throws()
    {
        Assert.Throws<DomainException>(() => Sample(quantity: -1));
    }

    [Test]
    public void Create_ZeroQuantity_IsAllowedButInactive()
    {
        var item = Sample(quantity: 0);

        Assert.That(item.Quantity, Is.EqualTo(0));
        Assert.That(item.IsActive, Is.False);
    }

    [Test]
    public void Create_SnipeAboveMax_Throws()
    {
        Assert.Throws<DomainException>(() => Sample(maxPrice: 12m, snipe: 13m));
    }

    [Test]
    public void DecideBid_NoCompetitor_HoldsBasePrice()
    {
        var item = Sample(basePrice: 10m, maxPrice: 12m, step: 0.1m);

        var decision = item.DecideBid(Bids(), walletBalance: null, currentOrderPrice: null);

        Assert.That(decision.Action, Is.EqualTo(BidAction.Place));
        Assert.That(decision.Price, Is.EqualTo(10m));
    }

    [Test]
    public void DecideBid_Outbid_RaisesByStep_CappedAtMax()
    {
        var item = Sample(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m);

        Assert.That(item.DecideBid(Bids(11m), null, null).Price, Is.EqualTo(11.1m));
        Assert.That(item.DecideBid(Bids(11.95m), null, null).Price, Is.EqualTo(12m));
    }

    [Test]
    public void EffectiveCeiling_CappedIsMax_UncappedIsWallet()
    {
        Assert.That(Sample(maxPrice: 12m, capped: true).EffectiveCeiling(999m), Is.EqualTo(12m));
        Assert.That(Sample(maxPrice: 12m, capped: false).EffectiveCeiling(50m), Is.EqualTo(50m));
        Assert.That(Sample(maxPrice: 12m, capped: false).EffectiveCeiling(null), Is.EqualTo(0m));
    }

    [Test]
    public void DecideBid_CompetitorAtCap_MatchesThem()
    {
        var item = Sample(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m);

        Assert.That(item.DecideBid(Bids(12m), walletBalance: null, currentOrderPrice: null).Price, Is.EqualTo(12m));
    }

    [Test]
    public void DecideBid_CompetitorAboveCap_RestsAtBase()
    {
        var item = Sample(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m);

        Assert.That(item.DecideBid(Bids(15m), walletBalance: null, currentOrderPrice: null).Price, Is.EqualTo(10m));
    }

    [Test]
    public void DecideBid_SkipsUnaffordableTopBid_OutbidsHighestReachable()
    {
        var item = Sample(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m);

        Assert.That(item.DecideBid(Bids(15m, 11m), walletBalance: null, currentOrderPrice: null).Price, Is.EqualTo(11.1m));
    }

    // Our own resting order is the only level in the book. It must not be read as someone to outbid - 11.1 would be
    // bidding against ourselves - but neither is it a reason to stay at 11: with no rival, base is the reference.
    [Test]
    public void DecideBid_OwnOrderOnly_ReturnsToBaseInsteadOfOutbiddingItself()
    {
        var item = Sample(basePrice: 10m, maxPrice: 12m, capped: true, step: 0.1m);

        var decision = item.DecideBid(BidsQ((11m, 1)), walletBalance: null, currentOrderPrice: 11m);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(decision.Action, Is.EqualTo(BidAction.Place));
            Assert.That(decision.Price, Is.EqualTo(10m));
        }
    }

    [Test]
    public void DecideBid_Uncapped_UsesWalletAsCeiling()
    {
        var item = Sample(basePrice: 10m, maxPrice: 12m, capped: false, step: 5m);

        Assert.That(item.DecideBid(Bids(11m), walletBalance: 20m, currentOrderPrice: null).Price, Is.EqualTo(16m));
        Assert.That(item.DecideBid(Bids(11m), walletBalance: 13m, currentOrderPrice: null).Price, Is.EqualTo(13m));
    }

    [Test]
    public void DecideBid_Undercut_CompetitorBelowBase_BidsJustAboveCompetitor()
    {
        var item = Sample(basePrice: 1m, maxPrice: 2m, capped: true, step: 0.01m, undercut: true);

        Assert.That(item.DecideBid(Bids(0.5m), walletBalance: null, currentOrderPrice: null).Price, Is.EqualTo(0.51m));
    }

    [Test]
    public void DecideBid_Undercut_NoCompetitor_HoldsBasePrice()
    {
        var item = Sample(basePrice: 1m, maxPrice: 2m, capped: true, step: 0.01m, undercut: true);

        Assert.That(item.DecideBid(Bids(), walletBalance: null, currentOrderPrice: null).Price, Is.EqualTo(1m));
    }

    [Test]
    public void DecideBid_NoUndercut_CompetitorBelowBase_HoldsBasePrice()
    {
        var item = Sample(basePrice: 1m, maxPrice: 2m, capped: true, step: 0.01m, undercut: false);

        Assert.That(item.DecideBid(Bids(0.5m), walletBalance: null, currentOrderPrice: null).Price, Is.EqualTo(1m));
    }

    [Test]
    public void DecideBid_CeilingBelowBase_DoesNothing()
    {
        var item = Sample(basePrice: 10m, maxPrice: 12m, capped: false, step: 0.1m);

        Assert.That(item.DecideBid(Bids(), walletBalance: 5m, currentOrderPrice: null).Action, Is.EqualTo(BidAction.None));
    }

    [Test]
    public void DecideBid_OrderAlreadyAtTarget_DoesNothing()
    {
        var item = Sample(basePrice: 10m, maxPrice: 12m, step: 0.1m);

        Assert.That(item.DecideBid(Bids(), walletBalance: null, currentOrderPrice: 10m).Action, Is.EqualTo(BidAction.None));
    }

    // The reported bug, buy side: resting above base with nobody bidding against us. Being top is exactly when there
    // is room to come down, so holding at 11 paid a whole point away on every fill.
    [Test]
    public void DecideBid_TopBidWithNoRival_ComesBackDownToBase()
    {
        var item = Sample(basePrice: 10m, maxPrice: 12m, step: 0.1m);

        var decision = item.DecideBid(Bids(), walletBalance: null, currentOrderPrice: 11m);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(decision.Action, Is.EqualTo(BidAction.Place));
            Assert.That(decision.Price, Is.EqualTo(10m));
        }
    }

    // A rival below us is still a rival: we step just above them rather than staying where we were.
    [Test]
    public void DecideBid_TopBidWithRivalBelow_DropsToOneStepAboveThem()
    {
        var item = Sample(basePrice: 10m, maxPrice: 12m, step: 0.1m);

        var decision = item.DecideBid(BidsQ((11.5m, 1), (10.5m, 1)), walletBalance: null, currentOrderPrice: 11.5m);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(decision.Action, Is.EqualTo(BidAction.Place));
            Assert.That(decision.Price, Is.EqualTo(10.6m));
        }
    }

    [Test]
    public void DecideBid_Undercut_WinningBelowBase_HoldsAndDoesNotJumpToBase()
    {
        var item = Sample(basePrice: 100m, maxPrice: 100m, capped: true, step: 0.01m, undercut: true);

        var decision = item.DecideBid(Bids(), walletBalance: null, currentOrderPrice: 0.29m);

        Assert.That(decision.Action, Is.EqualTo(BidAction.None));
    }

    [Test]
    public void DecideBid_BaseRaisedAboveHeldOrder_RePricesToBase()
    {
        var item = Sample(basePrice: 11m, maxPrice: 13m, step: 0.1m);

        var decision = item.DecideBid(Bids(), walletBalance: null, currentOrderPrice: 10m);

        Assert.That(decision.Action, Is.EqualTo(BidAction.Place));
        Assert.That(decision.Price, Is.EqualTo(11m));
    }

    [Test]
    public void DecideBid_MaxLoweredBelowHeldOrder_RePricesWithinCeiling()
    {
        var item = Sample(basePrice: 10m, maxPrice: 10.5m, capped: true, step: 0.1m);

        var decision = item.DecideBid(Bids(), walletBalance: null, currentOrderPrice: 11m);

        Assert.That(decision.Action, Is.EqualTo(BidAction.Place));
        Assert.That(decision.Price, Is.EqualTo(10m));
    }

    [Test]
    public void OwnsFill_OnlyAfterActiveSince()
    {
        var item = Sample();

        Assert.That(item.OwnsFill(item.ActiveSince.AddSeconds(1)), Is.True);
        Assert.That(item.OwnsFill(item.ActiveSince.AddSeconds(-1)), Is.False);
    }

    [Test]
    public void MatchesCurrency_ComparesStampedCurrency()
    {
        var item = Sample(currency: Currency.Usd);

        Assert.That(item.MatchesCurrency(Currency.Usd), Is.True);
        Assert.That(item.MatchesCurrency(Currency.Rub), Is.False);
    }

    [Test]
    public void Edit_ReStampsCurrency()
    {
        var item = Sample(currency: Currency.Usd);

        item.Edit("AK", Currency.Rub, 10m, 12m, true, false, 0.1m, 1, true, null, enabled: true);

        Assert.That(item.Currency, Is.EqualTo(Currency.Rub));
    }

    [Test]
    public void RecordFill_ExhaustingQuantity_DeactivatesButKeepsUserSwitch()
    {
        var item = Sample(quantity: 1);

        item.RecordFill();

        Assert.That(item.Quantity, Is.EqualTo(0));
        Assert.That(item.IsActive, Is.False);
        Assert.That(item.Enabled, Is.True);
    }

    [Test]
    public void SelectActive_NoneActive_ReturnsNull()
    {
        var disabled = Sample();
        disabled.Edit("AK", Currency.Usd, 10m, 12m, true, false, 0.1m, 1, true, null, enabled: false);
        var exhausted = Sample(quantity: 1);
        exhausted.RecordFill();

        Assert.That(BuyItem.SelectActive([disabled, exhausted]), Is.Null);
    }

    [Test]
    public void SelectActive_SkipsInactive_ReturnsActive()
    {
        var active = Sample();
        var exhausted = Sample(quantity: 1);
        exhausted.RecordFill();

        Assert.That(BuyItem.SelectActive([exhausted, active]), Is.SameAs(active));
    }

    [Test]
    public void IsSuppressed_EligibleNonWinner_IsTrue()
    {
        var item = Sample(currency: Currency.Usd);

        Assert.That(item.IsSuppressed(Currency.Usd, isWinner: false), Is.True);
        Assert.That(item.IsSuppressed(Currency.Usd, isWinner: true), Is.False);
    }

    [Test]
    public void IsSuppressed_InactiveOrMismatched_IsFalse()
    {
        var exhausted = Sample(quantity: 1);
        exhausted.RecordFill();

        Assert.That(exhausted.IsSuppressed(Currency.Usd, isWinner: false), Is.False);
        Assert.That(Sample(currency: Currency.Rub).IsSuppressed(Currency.Usd, isWinner: false), Is.False);
    }

    [Test]
    public void SelectActive_OldestActiveWins()
    {
        var older = Sample();
        var newer = Sample();
        newer.Edit("AK", Currency.Usd, 10m, 12m, true, false, 0.1m, 1, true, null, enabled: false);
        newer.Edit("AK", Currency.Usd, 10m, 12m, true, false, 0.1m, 1, true, null, enabled: true);

        Assert.That(BuyItem.SelectActive([newer, older]), Is.SameAs(older));
    }

    [Test]
    public void RecordFill_WithRemainingQuantity_StaysActive()
    {
        var item = Sample(quantity: 3);

        item.RecordFill();

        Assert.That(item.Quantity, Is.EqualTo(2));
        Assert.That(item.IsActive, Is.True);
    }

    // The venue rules are data now, so a venue with a coarser tick has to change the decision, not just compile.
    [Test]
    public void DecideBid_TreatsAMoveSmallerThanTheVenuesTick_AsNoChange()
    {
        var item = Sample(basePrice: 10m, maxPrice: 20m);
        var coarse = TestOperator.Rules() with { PriceTick = 1m };

        using (Assert.EnterMultipleScope())
        {
            // A competitor 0.05 above our order makes the target 10.15, a 0.15 move from where we rest.
            Assert.That(item.DecideBid(Bids(10.05m), null, 10m, coarse).Action, Is.EqualTo(BidAction.None));
            Assert.That(item.DecideBid(Bids(10.05m), null, 10m, TestOperator.Rules()).Action, Is.EqualTo(BidAction.Place));
        }
    }

    private static OperatorRules WholeUnits => TestOperator.Rules() with { PriceTick = 1m, MinListingPrice = 3m };

    [Test]
    public void DecideBid_OnAWholeUnitTick_RoundsTheOutbidDown()
    {
        var item = BuyItem.Create(WholeUnits, null, "AK", Hash, null, null, Currency.Usd, 200m, 240m, true, false, 1.5m, 1, true, null);

        Assert.That(item.DecideBid(Bids(224m), null, null, WholeUnits).Price, Is.EqualTo(225m));
    }

    // Down, even when that means levelling with the competitor rather than beating them: rounding a bid up would pay more
    // than the ceiling was set to allow, and paying more than was decided is the worse of the two outcomes.
    [Test]
    public void DecideBid_WhenRoundingDownOnlyLevelsWithTheCompetitor_StillRoundsDown()
    {
        var item = BuyItem.Create(WholeUnits, null, "AK", Hash, null, null, Currency.Usd, 200m, 240m, true, false, 0.5m, 1, true, null);

        Assert.That(item.DecideBid(Bids(224m), null, null, WholeUnits).Price, Is.EqualTo(224m));
    }

    [Test]
    public void DecideBid_WhenTheTickIsCoarserThanTheWholePrice_PlacesNothing()
    {
        var coarse = TestOperator.Rules() with { PriceTick = 1m };
        var item = BuyItem.Create(coarse, null, "AK", Hash, null, null, Currency.Usd, 0.6m, 0.8m, true, false, 0.1m, 1, true, null);

        Assert.That(item.DecideBid(Bids(), null, null, coarse).Action, Is.EqualTo(BidAction.None));
    }
}