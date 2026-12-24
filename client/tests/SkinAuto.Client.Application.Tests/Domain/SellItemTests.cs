using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Tests.Domain;

public class SellItemTests
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";

    private static SellItem Sample(decimal basePrice = 12m, decimal minPrice = 10m, bool capped = true, bool undercut = false, decimal step = 0.1m, int quantity = 1, Currency? currency = null) =>
        SellItem.Create(TestOperator.Rules(), null, "AK", Hash, null, null, currency ?? Currency.Usd, basePrice, minPrice, capped, undercut, step, quantity);

    private static List<BookLevel> Asks(params decimal[] prices) => [.. prices.Select(p => new BookLevel(p, 1))];

    private static List<BookLevel> AsksQ(params (decimal Price, int Qty)[] levels) => [.. levels.Select(l => new BookLevel(l.Price, l.Qty))];

    [Test]
    public void EffectiveFloor_TakesTheHigherOfHardFloorAndUserMin()
    {
        var capped = Sample(basePrice: 12m, minPrice: 3m, capped: true);
        Assert.That(capped.EffectiveFloor(), Is.EqualTo(3m));

        var uncapped = Sample(basePrice: 12m, minPrice: 3m, capped: false);
        Assert.That(uncapped.EffectiveFloor(), Is.EqualTo(0.5m));
    }

    [Test]
    public void FloorPrice_CappedIsMinPrice_UncappedIsNull()
    {
        Assert.That(Sample(capped: true, minPrice: 10m).FloorPrice, Is.EqualTo(10m));
        Assert.That(Sample(capped: false, minPrice: 10m).FloorPrice, Is.Null);
    }

    [Test]
    public void DecideAsk_NoCompetitor_NotListed_ListsAtBase()
    {
        var item = Sample(basePrice: 12m, minPrice: 10m, step: 0.1m);

        var decision = item.DecideAsk(Asks(), currentAskPrice: null);

        Assert.That(decision.Action, Is.EqualTo(AskAction.Place));
        Assert.That(decision.Price, Is.EqualTo(12m));
    }

    [Test]
    public void DecideAsk_CompetitorInRange_UndercutsByStep()
    {
        var item = Sample(basePrice: 12m, minPrice: 10m, capped: true, step: 0.1m);

        Assert.That(item.DecideAsk(Asks(11m), 12m).Price, Is.EqualTo(10.9m));
    }

    [Test]
    public void DecideAsk_UndercutClampedToFloor()
    {
        var item = Sample(basePrice: 12m, minPrice: 10m, capped: true, step: 0.1m);

        Assert.That(item.DecideAsk(Asks(10.05m), 12m).Price, Is.EqualTo(10m));
    }

    [Test]
    public void DecideAsk_CompetitorAtFloor_MatchesThem()
    {
        var item = Sample(basePrice: 12m, minPrice: 10m, capped: true, step: 0.1m);

        Assert.That(item.DecideAsk(Asks(10m), currentAskPrice: null).Price, Is.EqualTo(10m));
    }

    [Test]
    public void DecideAsk_CompetitorBelowFloor_RestsAtBase()
    {
        var item = Sample(basePrice: 12m, minPrice: 10m, capped: true, step: 0.1m);

        Assert.That(item.DecideAsk(Asks(9m), currentAskPrice: null).Price, Is.EqualTo(12m));
    }

    [Test]
    public void DecideAsk_NeverListsAboveBase_EvenWithAHighBook()
    {
        var item = Sample(basePrice: 0.6m, minPrice: 0.6m, capped: true, step: 0.1m);

        // No reachable competitor -> rest at base; the ask is capped at base and nothing (no bid, no ask) pushes it higher.
        Assert.That(item.DecideAsk(Asks(), currentAskPrice: null).Price, Is.EqualTo(0.6m));
    }

    [Test]
    public void DecideAsk_CompetitorAtHardFloor_MatchesThem()
    {
        var item = Sample(basePrice: 12m, minPrice: 0.5m, capped: true, step: 0.1m);

        Assert.That(item.DecideAsk(Asks(0.5m), currentAskPrice: null).Price, Is.EqualTo(0.5m));
    }

    [Test]
    public void Create_BasePriceBelowHardFloor_Throws()
    {
        Assert.Throws<DomainException>(() => Sample(basePrice: 0.4m, minPrice: 0.4m));
    }

    [Test]
    public void Create_MinPriceBelowHardFloor_Throws()
    {
        Assert.Throws<DomainException>(() => Sample(basePrice: 12m, minPrice: 0.4m));
    }

    // Cheapest with nobody to price against means base is the reference, so an ask left below base recovers to it. It
    // used to hold anywhere inside [min, base], which is how a listing pushed down by a rival stayed down after they left.
    [Test]
    public void DecideAsk_AlreadyCheapest_BelowBase_ClimbsBackToBase()
    {
        var item = Sample(basePrice: 12m, minPrice: 10m, step: 0.1m);

        Assert.That(item.DecideAsk(Asks(), currentAskPrice: 10.5m).Price, Is.EqualTo(12m));
    }

    [Test]
    public void DecideAsk_AlreadyCheapest_AtBase_Holds()
    {
        var item = Sample(basePrice: 12m, minPrice: 10m, step: 0.1m);

        Assert.That(item.DecideAsk(Asks(), currentAskPrice: 12m).Action, Is.EqualTo(AskAction.None));
    }

    [Test]
    public void DecideAsk_Uncapped_UndercutsBelowMin()
    {
        var item = Sample(basePrice: 12m, minPrice: 10m, capped: false, step: 0.1m);

        Assert.That(item.DecideAsk(Asks(5m), 12m).Price, Is.EqualTo(4.9m));
    }

    [Test]
    public void DecideAsk_ComputedTargetEqualsCurrent_Holds()
    {
        var item = Sample(basePrice: 12m, minPrice: 10m, step: 0.1m);

        Assert.That(item.DecideAsk(AsksQ((10m, 3)), currentAskPrice: 10m, listedCount: 1).Action, Is.EqualTo(AskAction.None));
    }

    [Test]
    public void DecideAsk_CompetitorTiedAtOurPrice_UndercutsByStep()
    {
        var item = Sample(basePrice: 12m, minPrice: 10m, step: 0.1m);

        Assert.That(item.DecideAsk(AsksQ((10.5m, 2)), currentAskPrice: 10.5m, listedCount: 1).Price, Is.EqualTo(10.4m));
    }

    // Our own resting listing is not somebody to undercut: the ask moves up to base, never a step down to 10.4.
    [Test]
    public void DecideAsk_OwnListingOnly_NotTreatedAsCompetitor()
    {
        var item = Sample(basePrice: 12m, minPrice: 10m, step: 0.1m);

        Assert.That(item.DecideAsk(AsksQ((10.5m, 1)), currentAskPrice: 10.5m, listedCount: 1).Price, Is.EqualTo(12m));
    }

    [Test]
    public void DecideAsk_UndercutByCompetitor_LowersBelowThem()
    {
        var item = Sample(basePrice: 12m, minPrice: 10m, step: 0.1m);

        Assert.That(item.DecideAsk(Asks(10.5m), 11m).Price, Is.EqualTo(10.4m));
    }

    [Test]
    public void DecideAsk_SkipsSubFloorSeller_UndercutsHigherReachableAsk()
    {
        var item = Sample(basePrice: 12m, minPrice: 10m, step: 0.1m);

        Assert.That(item.DecideAsk(Asks(9m, 10.8m), currentAskPrice: null).Price, Is.EqualTo(10.7m));
    }

    [Test]
    public void DecideAsk_NoUndercut_CompetitorAboveBase_NeverAsksAboveBase()
    {
        var item = Sample(basePrice: 5m, minPrice: 5m, step: 0.1m);

        Assert.That(item.DecideAsk(Asks(5.29m), currentAskPrice: null).Price, Is.EqualTo(5m));
    }

    [Test]
    public void DecideAsk_NoUndercut_CompetitorAboveBase_RestsAtBase()
    {
        var item = Sample(basePrice: 12m, minPrice: 10m, step: 0.1m);

        Assert.That(item.DecideAsk(Asks(12.5m), currentAskPrice: null).Price, Is.EqualTo(12m));
    }

    [Test]
    public void DecideAsk_Undercut_CompetitorAboveBase_AsksJustBelowCompetitor()
    {
        var item = Sample(basePrice: 11m, minPrice: 11m, capped: true, undercut: true, step: 0.01m);

        Assert.That(item.DecideAsk(Asks(12m), currentAskPrice: null).Price, Is.EqualTo(11.99m));
    }

    [Test]
    public void DecideAsk_Undercut_NoCompetitor_RestsAtBase()
    {
        var item = Sample(basePrice: 11m, minPrice: 11m, capped: true, undercut: true, step: 0.01m);

        Assert.That(item.DecideAsk(Asks(), currentAskPrice: null).Price, Is.EqualTo(11m));
    }

    // market.csgo.com's real USD shape: a 0.001 tick and a sub-cent minimum, which is what the reported prices need.
    private static OperatorRules MilliTick => TestOperator.Rules() with { PriceTick = 0.001m, MinListingPrice = 0.01m };

    private static SellItem MilliSample(bool undercut) =>
        SellItem.Create(MilliTick, null, "AK", Hash, null, null, Currency.Usd, 0.11m, 0.11m, capped: true, undercut, 0.001m, 1);

    // The reported bug: listed at base with the only other seller priced above us. SelectCompetitor calls that "already
    // best, nothing to do", so the ask never climbed and the toggle looked dead. Undercut must read the rival above us.
    [Test]
    public void DecideAsk_Undercut_ListedAtBase_RivalAboveUs_ClimbsToOneStepBelowThem()
    {
        var item = MilliSample(undercut: true);

        Assert.That(item.DecideAsk(AsksQ((0.11m, 1), (0.122m, 1)), MilliTick, currentAskPrice: 0.11m, listedCount: 1).Price, Is.EqualTo(0.121m));
    }

    // market.csgo.com does not aggregate its ask ladder: bid-ask returns one entry per seller, so two sellers tied at
    // 0.026 arrive as two separate 0.026x1 levels rather than one 0.026x2. SelectRival reads the cheapest entry and asks
    // whether it is bigger than our own listed count, which is the aggregated question - this pins that the split shape
    // reaches the same verdict, because on that ladder every entry is x1 and the count test can never separate them.
    [Test]
    public void DecideAsk_RivalTiedAtOurPrice_SplitAcrossTwoBookEntries_StillUndercutsThem()
    {
        var item = SellItem.Create(MilliTick, null, "AUG", Hash, null, null, Currency.Usd, 0.03m, 0.02m, true, true, 0.001m, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(item.DecideAsk(AsksQ((0.026m, 1), (0.026m, 1), (0.027m, 1)), MilliTick, 0.026m, 1).Price, Is.EqualTo(0.025m));
            Assert.That(item.RivalAsk(AsksQ((0.026m, 1), (0.026m, 1), (0.027m, 1)), MilliTick, 0.026m, 1), Is.EqualTo(0.026m));
        }
    }

    // Two of our own copies on a per-offer ladder are two entries, not one entry of two. Counting our copies against the
    // first entry alone left the second one looking like somebody else tied with us, and the bot undercut itself.
    [Test]
    public void DecideAsk_OurOwnTwoCopiesSplitAcrossTwoEntries_AreNotMistakenForARival()
    {
        var item = SellItem.Create(MilliTick, null, "AUG", Hash, null, null, Currency.Usd, 0.03m, 0.02m, true, true, 0.001m, 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(item.RivalAsk(AsksQ((0.026m, 1), (0.026m, 1), (0.027m, 1)), MilliTick, 0.026m, 2), Is.EqualTo(0.027m));
            Assert.That(item.DecideAsk(AsksQ((0.026m, 1), (0.026m, 1), (0.027m, 1)), MilliTick, 0.026m, 2).Action, Is.EqualTo(AskAction.None));
        }
    }

    // Two of ours and one of theirs, all at the same price: our count runs out partway along the run, and what is left is
    // a rival to undercut.
    [Test]
    public void DecideAsk_RivalTiedBeyondOurOwnTwoCopies_IsStillFound()
    {
        var item = SellItem.Create(MilliTick, null, "AUG", Hash, null, null, Currency.Usd, 0.03m, 0.02m, true, true, 0.001m, 2);

        Assert.That(
            item.DecideAsk(AsksQ((0.026m, 1), (0.026m, 1), (0.026m, 1), (0.027m, 1)), MilliTick, 0.026m, 2).Price,
            Is.EqualTo(0.025m));
    }

    // The same ladder minus the rival: the lone 0.026 is our own listing, so the next entry up is what we price against
    // and one step under it is where we already are. This is the shape the logs actually showed while the ask "looked
    // stuck" - holding here is correct, and `rival` is what tells the two apart.
    [Test]
    public void DecideAsk_OnlyOurOwnEntryAtOurPrice_PricesAgainstTheNextSellerUp_AndHolds()
    {
        var item = SellItem.Create(MilliTick, null, "AUG", Hash, null, null, Currency.Usd, 0.03m, 0.02m, true, true, 0.001m, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(item.DecideAsk(AsksQ((0.026m, 1), (0.027m, 1)), MilliTick, 0.026m, 1).Action, Is.EqualTo(AskAction.None));
            Assert.That(item.RivalAsk(AsksQ((0.026m, 1), (0.027m, 1)), MilliTick, 0.026m, 1), Is.EqualTo(0.027m));
        }
    }

    [Test]
    public void DecideAsk_Undercut_AlreadyOneStepBelowTheRival_Holds()
    {
        var item = MilliSample(undercut: true);

        Assert.That(item.DecideAsk(AsksQ((0.121m, 1), (0.122m, 1)), MilliTick, currentAskPrice: 0.121m, listedCount: 1).Action, Is.EqualTo(AskAction.None));
    }

    [Test]
    public void DecideAsk_Undercut_RivalDropsBelowUs_FollowsThemDown()
    {
        var item = MilliSample(undercut: true);

        Assert.That(item.DecideAsk(AsksQ((0.115m, 1), (0.121m, 1)), MilliTick, currentAskPrice: 0.121m, listedCount: 1).Price, Is.EqualTo(0.114m));
    }

    [Test]
    public void DecideAsk_Undercut_RivalBelowOurFloor_IsOutOfOurLeague_Holds()
    {
        var item = MilliSample(undercut: true);

        Assert.That(item.DecideAsk(AsksQ((0.105m, 1), (0.11m, 1)), MilliTick, currentAskPrice: 0.11m, listedCount: 1).Action, Is.EqualTo(AskAction.None));
    }

    private static SellItem RoomySample(bool undercut) =>
        SellItem.Create(MilliTick, null, "AK", Hash, null, null, Currency.Usd, 0.115m, 0.11m, capped: true, undercut, 0.001m, 1);

    // The reported bug, and the one the undercut fix missed: base 0.115, min 0.11, resting at 0.11 with every rival at
    // 0.12. Being the cheapest was read as "nothing to do", so the ask sat at the minimum and never recovered to base.
    [Test]
    public void DecideAsk_NoUndercut_RestingAtMin_RivalsAboveBase_ClimbsBackToBase()
    {
        var item = RoomySample(undercut: false);

        Assert.That(
            item.DecideAsk(AsksQ((0.11m, 1), (0.12m, 1), (0.12m, 13), (0.121m, 1)), MilliTick, currentAskPrice: 0.11m, listedCount: 1).Price,
            Is.EqualTo(0.115m));
    }

    // The same with nobody else on the book at all - the user's "even when there is no competitors".
    [Test]
    public void DecideAsk_NoUndercut_RestingAtMin_BookHoldsOnlyUs_ClimbsBackToBase()
    {
        var item = RoomySample(undercut: false);

        Assert.That(
            item.DecideAsk(AsksQ((0.11m, 1)), MilliTick, currentAskPrice: 0.11m, listedCount: 1).Price,
            Is.EqualTo(0.115m));
    }

    // A rival inside [min, base] is still worth rising to meet: one step under them beats resting at the minimum, and
    // base is the only thing that caps it while undercut is off.
    [Test]
    public void DecideAsk_NoUndercut_RestingAtMin_RivalBelowBase_ClimbsToOneStepBelowThem()
    {
        var item = RoomySample(undercut: false);

        Assert.That(
            item.DecideAsk(AsksQ((0.11m, 1), (0.114m, 1)), MilliTick, currentAskPrice: 0.11m, listedCount: 1).Price,
            Is.EqualTo(0.113m));
    }

    // Having climbed to base, the next pass must find nothing to do - otherwise the fix trades a stuck ask for a churning
    // one, re-listing every cycle.
    [Test]
    public void DecideAsk_NoUndercut_RestingAtBase_RivalsAboveBase_Holds()
    {
        var item = RoomySample(undercut: false);

        Assert.That(
            item.DecideAsk(AsksQ((0.115m, 1), (0.12m, 1)), MilliTick, currentAskPrice: 0.115m, listedCount: 1).Action,
            Is.EqualTo(AskAction.None));
    }

    [Test]
    public void DecideAsk_Undercut_RestingAtMin_RivalsAboveBase_ClimbsPastBaseToOneStepBelowThem()
    {
        var item = RoomySample(undercut: true);

        Assert.That(
            item.DecideAsk(AsksQ((0.11m, 1), (0.12m, 1)), MilliTick, currentAskPrice: 0.11m, listedCount: 1).Price,
            Is.EqualTo(0.119m));
    }

    // Without undercut the same book must not move: base stays a ceiling, and a rival above us is not our problem.
    [Test]
    public void DecideAsk_NoUndercut_ListedAtBase_RivalAboveUs_Holds()
    {
        var item = MilliSample(undercut: false);

        Assert.That(item.DecideAsk(AsksQ((0.11m, 1), (0.122m, 1)), MilliTick, currentAskPrice: 0.11m, listedCount: 1).Action, Is.EqualTo(AskAction.None));
    }

    [Test]
    public void DecideAsk_Undercut_WinningAboveBase_HoldsAndDoesNotDropToBase()
    {
        var item = Sample(basePrice: 11m, minPrice: 11m, capped: true, undercut: true, step: 0.01m);

        Assert.That(item.DecideAsk(Asks(), currentAskPrice: 11.99m).Action, Is.EqualTo(AskAction.None));
    }

    [Test]
    public void DecideAsk_NoUndercut_ListedAboveBase_RePricesDownToBase()
    {
        var item = Sample(basePrice: 11m, minPrice: 11m, capped: true, undercut: false, step: 0.01m);

        Assert.That(item.DecideAsk(Asks(), currentAskPrice: 11.99m).Price, Is.EqualTo(11m));
    }

    [Test]
    public void CopiesToList_ShortfallBoundedByAvailable()
    {
        var item = Sample(quantity: 5);

        Assert.That(item.CopiesToList(currentlyListed: 2, availableToList: 10), Is.EqualTo(3));
        Assert.That(item.CopiesToList(currentlyListed: 0, availableToList: 2), Is.EqualTo(2));
        Assert.That(item.CopiesToList(currentlyListed: 5, availableToList: 4), Is.EqualTo(0));
    }

    [Test]
    public void DecideAsk_Inactive_DoesNothing()
    {
        var item = Sample(quantity: 0);

        Assert.That(item.DecideAsk(Asks(11m), currentAskPrice: null).Action, Is.EqualTo(AskAction.None));
    }

    [Test]
    public void Create_BasePriceNotPositive_Throws()
    {
        Assert.Throws<DomainException>(() => Sample(basePrice: 0m));
    }

    [Test]
    public void Create_MinAboveBase_Throws()
    {
        Assert.Throws<DomainException>(() => Sample(basePrice: 10m, minPrice: 11m));
    }

    [Test]
    public void Create_MinNotPositive_Throws()
    {
        Assert.Throws<DomainException>(() => Sample(minPrice: 0m));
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
    public void Create_NormalizesPhase()
    {
        var item = SellItem.Create(TestOperator.Rules(), null, "Glock", "Glock-18 | Gamma Doppler (Field-Tested)", "Phase3", null, Currency.Usd, 12m, 10m, true, false, 0.1m, 1);

        Assert.That(item.Phase, Is.EqualTo("phase3"));
    }

    [Test]
    public void RecordSale_ExhaustingQuantity_DeactivatesButKeepsUserSwitch()
    {
        var item = Sample(quantity: 1);

        item.RecordSale();

        Assert.That(item.Quantity, Is.EqualTo(0));
        Assert.That(item.IsActive, Is.False);
        Assert.That(item.Enabled, Is.True);
    }

    [Test]
    public void OwnsSale_FromJustBeforeListedSince_ToAllowForClockSkew()
    {
        var item = Sample();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(item.OwnsSale(item.ListedSince.AddSeconds(1)), Is.True);
            Assert.That(item.OwnsSale(item.ListedSince.AddMinutes(-4)), Is.True);
            Assert.That(item.OwnsSale(item.ListedSince.AddMinutes(-6)), Is.False);
        }
    }

    [Test]
    public void Edit_ReStampsCurrencyAndReListing()
    {
        var item = Sample(currency: Currency.Usd);
        item.Edit(TestOperator.Rules(), "AK", Currency.Usd, 12m, 10m, true, false, 0.1m, 1, enabled: false);
        var before = item.ListedSince;

        item.Edit(TestOperator.Rules(), "AK", Currency.Rub, 12m, 10m, true, false, 0.1m, 1, enabled: true);

        Assert.That(item.Currency, Is.EqualTo(Currency.Rub));
        Assert.That(item.ListedSince, Is.GreaterThanOrEqualTo(before));
    }

    // 0.50 was a TM constant baked into the domain until the multi-venue refactor. A venue with a lower minimum must now be
    // able to accept a price TM would have refused.
    [Test]
    public void Create_BelowTheVenueMinimum_Throws_ButAVenueWithALowerOneAccepts()
    {
        var penny = TestOperator.Rules() with { MinListingPrice = 0.03m };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => SellItem.Create(TestOperator.Rules(), null, "AK", Hash, null, null, Currency.Usd, 0.2m, 0.1m, true, false, 0.01m, 1),
                Throws.TypeOf<DomainException>());
            Assert.That(
                SellItem.Create(penny, null, "AK", Hash, null, null, Currency.Usd, 0.2m, 0.1m, true, false, 0.01m, 1).BasePrice,
                Is.EqualTo(0.2m));
        }
    }

    // The Steam Market probes measured a 1.00 tick on a UAH Steam wallet, where an unrounded ask is refused outright. TM's 0.01 tick hid
    // this for as long as it was the only venue.
    private static OperatorRules WholeUnits => TestOperator.Rules() with { PriceTick = 1m, MinListingPrice = 3m };

    private static SellItem Priced(decimal basePrice, decimal minPrice, decimal step) =>
        SellItem.Create(WholeUnits, null, "AK", Hash, null, null, Currency.Usd, basePrice, minPrice, capped: true, undercut: false, step, 1);

    [Test]
    public void DecideAsk_OnAWholeUnitTick_RoundsTheUndercutDown()
    {
        var item = Priced(basePrice: 240m, minPrice: 200m, step: 0.5m);

        Assert.That(item.DecideAsk(Asks(225m), WholeUnits, currentAskPrice: null).Price, Is.EqualTo(224m));
    }

    // Down is the direction that keeps an undercut an undercut, but not through the user's own minimum - there the next
    // tick up is the only price that is both legal and allowed.
    [Test]
    public void DecideAsk_WhenRoundingDownWouldBreakTheFloor_TakesTheNextTickUp()
    {
        var item = Priced(basePrice: 240m, minPrice: 224.5m, step: 0.5m);

        Assert.That(item.DecideAsk(Asks(225m), WholeUnits, currentAskPrice: null).Price, Is.EqualTo(225m));
    }

    [Test]
    public void DecideAsk_WhenNoTickFitsBetweenFloorAndCeiling_ListsNothing()
    {
        var item = Priced(basePrice: 224.8m, minPrice: 224.2m, step: 0.5m);

        Assert.That(item.DecideAsk(Asks(), WholeUnits, currentAskPrice: null).Action, Is.EqualTo(AskAction.None));
    }

    [Test]
    public void EffectiveFloor_FollowsTheVenueMinimum()
    {
        var item = Sample(basePrice: 12m, minPrice: 10m, capped: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(item.EffectiveFloor(TestOperator.Rules()), Is.EqualTo(0.5m));
            Assert.That(item.EffectiveFloor(TestOperator.Rules() with { MinListingPrice = 0.03m }), Is.EqualTo(0.03m));
        }
    }
}