using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using System.Net;

namespace SkinAuto.Client.Integration.Tests.Steam;

// The write surface that moves an item. Everything here is about the wire shape Steam accepts: it answers a malformed
// send with an empty offer rather than an error, so the form itself is what has to be asserted.
public class SteamTradeOffersTests : SteamTestBase
{
    private const ulong BuyerSteamId64 = 76561198123456789UL;
    private const uint BuyerAccountId = 163191061U;

    private static TradeOfferDraft Draft(ulong partner = BuyerSteamId64) =>
        new(SteamAccount.FromEither(partner), "tok3n", "hash 123/abc", [new TradeOfferAsset(730, 2, 987654321L)]);

    private async Task<T> WithOffersAsync<T>(Func<ISteamTradeOffers, Task<T>> action)
    {
        await StoreSecretAsync(SecretNames.SteamMobileRefreshToken, FakeSteamApiHandler.MakeJwt(Steam.SteamId));
        using var scope = NewScope();
        return await action(scope.ServiceProvider.GetRequiredService<ISteamTradeOffers>());
    }

    [Test]
    public async Task Send_ReturnsTheOfferIdAndConfirmationFlag()
    {
        Community.SentTradeOfferId = "88123";
        Community.SendNeedsConfirmation = true;

        var result = await WithOffersAsync(o => o.SendAsync(Draft()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result!.Accepted, Is.True);
            Assert.That(result.Offer!.Value.Value, Is.EqualTo("88123"));
            Assert.That(result.NeedsConfirmation, Is.True);
        }
    }

    // Steam answers a send it will not accept with a bare 500 and an HTML body, so Refit throws rather than returning
    // the strError shape above. Left to throw it is indistinguishable from the network being down - one is a standing
    // reason to stop and tell the user, the other is worth retrying in twenty seconds.
    [Test]
    public async Task Send_SteamAnswers500_IsARefusalNamingTheListingCollision()
    {
        Community.TradeOfferStatus = HttpStatusCode.InternalServerError;

        var result = await WithOffersAsync(o => o.SendAsync(Draft()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result!.Accepted, Is.False);
            Assert.That(result.Offer, Is.Null);
            Assert.That(result.Error, Does.Contain("Steam Market"));
        }
    }

    // Anything else stays a plain statement of what happened: only the 500 has a cause worth naming.
    [Test]
    public async Task Send_SteamAnswersAnotherStatus_IsARefusalWithoutGuessingWhy()
    {
        Community.TradeOfferStatus = HttpStatusCode.BadGateway;

        var result = await WithOffersAsync(o => o.SendAsync(Draft()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result!.Accepted, Is.False);
            Assert.That(result.Error, Does.Contain("502"));
            Assert.That(result.Error, Does.Not.Contain("Steam Market"));
        }
    }

    // contextid and assetid as JSON strings, and version = assets + 1. Steam creates an empty offer when either is wrong
    // and reports success anyway, so this is the assertion that catches a silent no-op delivery.
    [Test]
    public async Task Send_PostsTheShapeSteamRequires()
    {
        await WithOffersAsync(o => o.SendAsync(Draft()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Community.LastTradeOfferForm, Does.Contain("%22contextid%22%3A%222%22"));
            Assert.That(Community.LastTradeOfferForm, Does.Contain("%22assetid%22%3A%22987654321%22"));
            Assert.That(Community.LastTradeOfferForm, Does.Contain("%22version%22%3A2"));
            Assert.That(Community.LastTradeOfferForm, Does.Contain("trade_offer_access_token"));
        }
    }

    // The message carries the venue's tracking hash: Steam does not care, the venue does, and a dropped one means the
    // buyer gets the item and the seller is never credited.
    [Test]
    public async Task Send_PassesTheVenueTrackingMessageVerbatim()
    {
        await WithOffersAsync(o => o.SendAsync(Draft()));

        Assert.That(Community.LastTradeOfferForm, Does.Contain("hash+123%2Fabc"));
    }

    // The form field is the 64-bit steamid and the Referer the 32-bit account id. Swapping them addresses the offer to a
    // different account, which is the one bug in this file that loses an item outright.
    [Test]
    public async Task Send_UsesSteamId64InTheFormAndAccountIdInTheReferer()
    {
        await WithOffersAsync(o => o.SendAsync(Draft()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Community.LastTradeOfferForm, Does.Contain($"partner={BuyerSteamId64}"));
            Assert.That(Community.LastReferer, Does.Contain($"partner={BuyerAccountId}"));
        }
    }

    // The venue reports the 32-bit account id; widening it is what makes the two forms interchangeable at this seam.
    [Test]
    public async Task Send_WidensA32BitPartnerToTheSameSteamId()
    {
        await WithOffersAsync(o => o.SendAsync(Draft(BuyerAccountId)));

        Assert.That(Community.LastTradeOfferForm, Does.Contain($"partner={BuyerSteamId64}"));
    }

    [Test]
    public async Task Send_WhenSteamRefuses_IsRejectedWithTheReason()
    {
        Community.TradeOfferError = "That user's inventory is private.";

        var result = await WithOffersAsync(o => o.SendAsync(Draft()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result!.Accepted, Is.False);
            Assert.That(result.Error, Is.EqualTo("That user's inventory is private."));
        }
    }

    // Null, not Rejected: no session is recoverable next cycle, and the coordinator must not record it as a failed sale.
    [Test]
    public async Task Send_WithoutASteamSession_IsNull()
    {
        using var scope = NewScope();

        var result = await scope.ServiceProvider.GetRequiredService<ISteamTradeOffers>().SendAsync(Draft());

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task Send_WithNoItems_IsRejectedWithoutCallingSteam()
    {
        var draft = new TradeOfferDraft(SteamAccount.FromEither(BuyerSteamId64), "tok3n", "hash", []);

        var result = await WithOffersAsync(o => o.SendAsync(draft));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result!.Accepted, Is.False);
            Assert.That(Community.CallsTo("send"), Is.Zero);
        }
    }

    [Test]
    public async Task Cancel_WhenSteamAgrees_IsTrue()
    {
        Assert.That(await WithOffersAsync(o => o.CancelAsync(new TradeOfferId("5150"))), Is.True);
    }

    [Test]
    public async Task Cancel_WhenSteamRefuses_IsFalse()
    {
        Community.TradeOfferError = "gone";

        Assert.That(await WithOffersAsync(o => o.CancelAsync(new TradeOfferId("5150"))), Is.False);
    }

    // Steam answers a cancel it will not do the same way it answers a refused send: a status and an HTML body, not the
    // strError shape. Left to throw, it escapes the delivery pass and takes that cycle's confirmations down with it.
    [Test]
    public async Task Cancel_SteamAnswersAnErrorStatus_IsFalseRatherThanThrowing()
    {
        Community.TradeOfferStatus = HttpStatusCode.BadRequest;

        Assert.That(await WithOffersAsync(o => o.CancelAsync(new TradeOfferId("5150"))), Is.False);
    }

    [Test]
    public async Task Cancel_WithoutASteamSession_IsFalse()
    {
        using var scope = NewScope();

        Assert.That(
            await scope.ServiceProvider.GetRequiredService<ISteamTradeOffers>().CancelAsync(new TradeOfferId("5150")),
            Is.False);
    }

    private static object Offer(int state = 2, bool ours = false, int giving = 0, int receiving = 1) => new
    {
        tradeofferid = "6001",
        accountid_other = BuyerAccountId,
        trade_offer_state = state,
        is_our_offer = ours,
        items_to_give = Enumerable.Range(0, giving).Select(i => new { assetid = $"{i}" }),
        items_to_receive = Enumerable.Range(0, receiving).Select(i => new { assetid = $"{i}" }),
    };

    private static IncomingOffer Incoming() =>
        new(new TradeOfferId("6001"), SteamAccount.FromEither(BuyerAccountId), Active: true, Ours: false, Giving: 0, Receiving: [48563057356L]);

    [Test]
    public async Task Find_ReadsTheOfferAsSteamDescribesIt_WideningThePartnerToItsSteamId()
    {
        Steam.TradeOffer = Offer(giving: 1, receiving: 2);

        var offer = await WithOffersAsync(o => o.FindAsync(new TradeOfferId("6001")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offer!.Partner.SteamId64, Is.EqualTo(BuyerSteamId64));
            Assert.That(offer.Active, Is.True);
            Assert.That(offer.Ours, Is.False);
            Assert.That(offer.Giving, Is.EqualTo(1));
            Assert.That(offer.Receiving, Is.EqualTo([0L, 1L]));
        }
    }

    [TestCase(3, false, 0, 1, false)]
    [TestCase(2, true, 0, 1, false)]
    [TestCase(2, false, 1, 1, false)]
    [TestCase(2, false, 0, 0, false)]
    [TestCase(2, false, 0, 1, true)]
    public async Task Find_IsSafeToAcceptOnlyForAnActiveOfferFromThemThatTakesNothing(
        int state, bool ours, int giving, int receiving, bool safe)
    {
        Steam.TradeOffer = Offer(state, ours, giving, receiving);

        var offer = await WithOffersAsync(o => o.FindAsync(new TradeOfferId("6001")));

        Assert.That(offer!.IsSafeToAccept, Is.EqualTo(safe));
    }

    [Test]
    public async Task Find_AnOfferSteamDoesNotKnow_IsNull()
    {
        Assert.That(await WithOffersAsync(o => o.FindAsync(new TradeOfferId("6001"))), Is.Null);
    }

    [Test]
    public async Task Find_WithoutASteamSession_IsNull()
    {
        using var scope = NewScope();

        Assert.That(
            await scope.ServiceProvider.GetRequiredService<ISteamTradeOffers>().FindAsync(new TradeOfferId("6001")),
            Is.Null);
    }

    // The partner field is the 64-bit steamid and the Referer the offer's own page - Steam refuses the accept otherwise.
    [Test]
    public async Task Accept_PostsTheOfferAndPartnerFromTheOffersOwnPage()
    {
        var accepted = await WithOffersAsync(o => o.AcceptAsync(Incoming()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.True);
            Assert.That(Community.CallsTo("accept"), Is.EqualTo(1));
            Assert.That(Community.LastTradeOfferForm, Does.Contain("tradeofferid=6001"));
            Assert.That(Community.LastTradeOfferForm, Does.Contain($"partner={BuyerSteamId64}"));
            Assert.That(Community.LastReferer, Does.EndWith("/tradeoffer/6001/"));
        }
    }

    [Test]
    public async Task Accept_WhenSteamRefuses_IsFalse()
    {
        Community.TradeOfferError = "This trade offer is no longer valid.";

        Assert.That(await WithOffersAsync(o => o.AcceptAsync(Incoming())), Is.False);
    }

    [Test]
    public async Task Accept_SteamAnswersWithoutATradeId_IsNotAnAcceptance()
    {
        Community.AcceptedTradeId = null;

        Assert.That(await WithOffersAsync(o => o.AcceptAsync(Incoming())), Is.False);
    }

    [Test]
    public async Task Accept_SteamAnswersAnErrorStatus_IsFalseRatherThanThrowing()
    {
        Community.TradeOfferStatus = HttpStatusCode.InternalServerError;

        Assert.That(await WithOffersAsync(o => o.AcceptAsync(Incoming())), Is.False);
    }

    [Test]
    public async Task Accept_WithoutASteamSession_IsFalse()
    {
        using var scope = NewScope();

        var accepted = await scope.ServiceProvider.GetRequiredService<ISteamTradeOffers>().AcceptAsync(Incoming());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.False);
            Assert.That(Community.CallsTo("accept"), Is.Zero);
        }
    }
}