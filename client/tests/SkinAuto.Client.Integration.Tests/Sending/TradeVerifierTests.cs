using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;

namespace SkinAuto.Client.Integration.Tests.Sending;

// The keystone: confirm ONLY on a deterministic market match; everything else is held. Fail-closed.
public class TradeVerifierTests
{
    private static PendingConfirmation TradeConf(string creatorId, string id = "c1") =>
        new(id, SteamConfirmationType.Trade, creatorId, "nonce");

    private static ExpectedTrade Trade(string offerId, string botId = "bot1") =>
        new(offerId, botId, TradeDirection.In, OperatorId.Tm);

    [Test]
    public void Match_WhenCreatorIdEqualsTradeOfferId_IsAllowed()
    {
        var decisions = TradeVerifier.Verify([TradeConf("777")], [Trade("777")]);

        Assert.That(decisions, Has.Count.EqualTo(1));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(decisions[0].Allowed, Is.True);
            Assert.That(decisions[0].Match!.BotId, Is.EqualTo("bot1"));
            Assert.That(decisions[0].Kind, Is.EqualTo(ConfirmationKind.Trade));
        }
    }

    [Test]
    public void UnknownCreatorId_IsHeld()
    {
        var decisions = TradeVerifier.Verify([TradeConf("999")], [Trade("777")]);

        Assert.That(decisions[0].Allowed, Is.False);
    }

    [Test]
    public void NoExpectedTrades_HoldsEverything()
    {
        var decisions = TradeVerifier.Verify([TradeConf("777"), TradeConf("888", "c2")], []);

        Assert.That(decisions.Select(d => d.Allowed), Is.All.False);
    }

    [Test]
    public void MarketConfirmation_IsHeld_EvenWhenIdMatches()
    {
        var marketConf = new PendingConfirmation("c1", "12", "777", "nonce", "Community Market");

        var decisions = TradeVerifier.Verify([marketConf], [Trade("777")]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(decisions[0].Allowed, Is.False);
            Assert.That(decisions[0].Kind, Is.EqualTo(ConfirmationKind.Market));
        }
    }

    // mobileconf takes no language parameter, so the headline arrives in the account's language. Classifying on the
    // numeric type is what keeps a non-English account's market confirmations out of the "Other" bucket.
    [TestCase(SteamConfirmationType.MarketListing)]
    [TestCase(SteamConfirmationType.MarketPurchase)]
    public void MarketConfirmation_IsRecognisedByType_WhenTheHeadlineIsLocalised(string type)
    {
        var localised = new PendingConfirmation("c1", type, "777", "nonce", "Торговая площадка");

        var decisions = TradeVerifier.Verify([localised], []);

        Assert.That(decisions[0].Kind, Is.EqualTo(ConfirmationKind.Market));
    }

    // The other half: an unseen market type still gets the right label off the headline.
    [Test]
    public void MarketConfirmation_IsRecognisedByHeadline_WhenTheTypeIsUnknown()
    {
        var unknown = new PendingConfirmation("c1", "99", "777", "nonce", "Community Market");

        var decisions = TradeVerifier.Verify([unknown], []);

        Assert.That(decisions[0].Kind, Is.EqualTo(ConfirmationKind.Market));
    }

    [TestCase("4")]
    [TestCase("5")]
    [TestCase("6")]
    [TestCase("9")]
    public void AccountSecurityConfirmation_IsDroppedEntirely(string type)
    {
        var decisions = TradeVerifier.Verify([new PendingConfirmation("c1", type, "777", "nonce")], [Trade("777")]);

        Assert.That(decisions, Is.Empty);
    }

    // 12 used to belong here: with no recognised headline it fell through as "Other". It is now a known market type,
    // so only genuinely unknown numbers reach this bucket.
    [TestCase("1")]
    [TestCase("11")]
    [TestCase("99")]
    public void UnnamedConfirmation_IsHeldAsOther(string type)
    {
        var decisions = TradeVerifier.Verify([new PendingConfirmation("c1", type, "777", "nonce", "Something else")], [Trade("777")]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(decisions[0].Kind, Is.EqualTo(ConfirmationKind.Other));
            Assert.That(decisions[0].Allowed, Is.False);
        }
    }

    [Test]
    public void MixedBatch_AllowsOnlyMatches()
    {
        var decisions = TradeVerifier.Verify(
            [TradeConf("777", "c1"), TradeConf("999", "c2"), TradeConf("888", "c3")],
            [Trade("777"), Trade("888")]);

        Assert.That(decisions.Where(d => d.Allowed).Select(d => d.Confirmation.Id), Is.EquivalentTo(["c1", "c3"]));
    }

    [Test]
    public void EmptyTradeOfferIdsInExpected_AreIgnored()
    {
        var decisions = TradeVerifier.Verify([TradeConf("")], [Trade("")]);

        Assert.That(decisions[0].Allowed, Is.False);
    }
}