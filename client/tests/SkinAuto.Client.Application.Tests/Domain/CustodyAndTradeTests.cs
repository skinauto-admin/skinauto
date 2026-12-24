using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Custody;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Tests.Domain;

public class CustodyAndTradeTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 3, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void SteamAuthenticator_Link_IsTheLinkedSingleton()
    {
        var authenticator = SteamAuthenticator.Link(76561198000000001UL, backupsAcknowledged: false, Now);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(authenticator.Id, Is.EqualTo(SteamAuthenticator.SingletonId));
            Assert.That(authenticator.SteamId, Is.EqualTo(76561198000000001UL));
            Assert.That(authenticator.Linked, Is.True);
            Assert.That(authenticator.BackupsAcknowledged, Is.False);
            Assert.That(authenticator.LinkedAtUtc, Is.EqualTo(Now));
        }
    }

    // A relink is a new authenticator: the backup gate has to be passed again, not inherited from the old one.
    [Test]
    public void SteamAuthenticator_RelinkTo_ReplacesTheAccount_AndResetsTheBackupGate()
    {
        var authenticator = SteamAuthenticator.Link(1UL, backupsAcknowledged: true, Now);
        authenticator.Linked = false;

        authenticator.RelinkTo(2UL, backupsAcknowledged: false, Now.AddDays(1));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(authenticator.Id, Is.EqualTo(SteamAuthenticator.SingletonId));
            Assert.That(authenticator.SteamId, Is.EqualTo(2UL));
            Assert.That(authenticator.Linked, Is.True);
            Assert.That(authenticator.BackupsAcknowledged, Is.False);
            Assert.That(authenticator.LinkedAtUtc, Is.EqualTo(Now.AddDays(1)));
        }
    }

    [TestCase(TradeStatus.AwaitingConfirm, true)]
    [TestCase(TradeStatus.UnmatchedHeld, true)]
    [TestCase(TradeStatus.Expected, false)]
    [TestCase(TradeStatus.OfferCreated, false)]
    [TestCase(TradeStatus.Confirmed, false)]
    [TestCase(TradeStatus.Failed, false)]
    [TestCase(TradeStatus.Expired, false)]
    [TestCase(TradeStatus.Cancelled, false)]
    public void TradeStatus_AwaitsSteam_OnlyWhileAConfirmationIsOpen(string status, bool awaits)
    {
        Assert.That(TradeStatus.AwaitsSteam(status), Is.EqualTo(awaits));
    }

    [Test]
    public void Instructions_None_IsNoActionAtZero_AndPlaceCarriesThePrice()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(AskInstruction.None, Is.EqualTo(new AskInstruction(AskAction.None, 0m)));
            Assert.That(AskInstruction.Place(12.5m), Is.EqualTo(new AskInstruction(AskAction.Place, 12.5m)));
            Assert.That(BidInstruction.None, Is.EqualTo(new BidInstruction(BidAction.None, 0m)));
            Assert.That(BidInstruction.Place(9.99m), Is.EqualTo(new BidInstruction(BidAction.Place, 9.99m)));
        }
    }

    [Test]
    public void BookLevel_IsComparedByValue()
    {
        Assert.That(new BookLevel(1.5m, 3), Is.EqualTo(new BookLevel(1.50m, 3)).And.Not.EqualTo(new BookLevel(1.5m, 4)));
    }
}