using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Domain.Accounts;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Sending;

// The half of Sending that was missing: in p2p nobody sends us an offer, so a sold item is only delivered if this
// coordinator builds one. Gated on the authenticator keystone and on the dry-run policy, and silent about nothing.
public class DeliveryCoordinatorTests
{
    private const ulong Buyer = 76561198000000001UL;

    private Mock<ISteamConfirmations> _confirmations = null!;
    private Mock<ISteamTradeOffers> _offers = null!;
    private Mock<ITestVenue> _venue = null!;
    private TogglePolicy _policy = null!;
    private Mock<IDesktopNotifier> _desktop = null!;
    private List<TradeLog> _logged = null!;
    private OutstandingDeliveries _outstanding = null!;
    private SelfHandledConfirmations _selfHandled = null!;

    [SetUp]
    public void SetUp()
    {
        _confirmations = new Mock<ISteamConfirmations>();
        _confirmations.Setup(c => c.IsReadyAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _offers = new Mock<ISteamTradeOffers>();
        _offers.Setup(o => o.CancelAsync(It.IsAny<TradeOfferId>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _venue = TestVenue.Create();
        _venue.Setup(v => v.GetPendingHandoversAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _policy = new TogglePolicy();
        _policy.SetDryRun(false);
        _desktop = new Mock<IDesktopNotifier>();
        _logged = [];
        _outstanding = new OutstandingDeliveries(new InMemoryDeliveryAttempts());
        _selfHandled = new SelfHandledConfirmations();
        Confirms();
    }

    // The offer's own confirmation, keyed on creator_id exactly as Steam reports it for a trade we sent.
    private void Confirms(
        string tradeOfferId = "99001",
        bool accepted = true,
        string? headline = null,
        IReadOnlyList<string>? summary = null,
        string? icon = null)
    {
        _confirmations.Setup(c => c.FetchPendingAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new PendingConfirmation("cf1", SteamConfirmationType.Trade, tradeOfferId, "nonce", headline, summary, icon)]);
        _confirmations.Setup(c => c.ConfirmAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(accepted);
    }

    private DeliveryCoordinator Build()
    {
        var store = new Mock<ITradeLogStore>();
        store.Setup(s => s.UpsertAsync(It.IsAny<TradeLog>(), It.IsAny<CancellationToken>()))
            .Callback<TradeLog, CancellationToken>((log, _) =>
            {
                _logged.RemoveAll(t => t.TradeOfferId == log.TradeOfferId);
                _logged.Add(log);
            })
            .Returns(Task.CompletedTask);
        store.Setup(s => s.SetStatusAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, CancellationToken>((id, status, _) =>
            {
                if (_logged.FirstOrDefault(t => t.TradeOfferId == id) is { } row)
                {
                    row.Status = status;
                }
            })
            .Returns(Task.CompletedTask);
        store.Setup(s => s.DeleteAsync(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .Callback<IReadOnlyList<string>, CancellationToken>((ids, _) => _logged.RemoveAll(t => ids.Contains(t.TradeOfferId)))
            .Returns(Task.CompletedTask);
        store.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _logged);
        return new DeliveryCoordinator(
            _confirmations.Object,
            _offers.Object,
            TestVenue.Registry(_venue.Object),
            _policy,
            store.Object,
            new TradeNotifier(_desktop.Object, _confirmations.Object, NotificationSettings(), SingleProfile(), NullLogger<TradeNotifier>.Instance),
            _outstanding,
            _selfHandled,
            NullLogger<DeliveryCoordinator>.Instance);
    }

    private static PendingHandover Handover(long assetId = 555, string? operatorRef = "Cs2") =>
        new(
            new TradeOfferDraft(
                SteamAccount.FromEither(Buyer),
                "tok3n",
                "market tracking hash",
                [new TradeOfferAsset(730, 2, assetId)]),
            operatorRef);

    private void Pending(params PendingHandover[] handovers) =>
        _venue.Setup(v => v.GetPendingHandoversAsync(It.IsAny<CancellationToken>())).ReturnsAsync(handovers);

    private void Sends(string tradeOfferId = "99001", bool needsConfirmation = true) =>
        _offers.Setup(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(TradeOfferSendResult.Sent(new TradeOfferId(tradeOfferId), needsConfirmation));

    [Test]
    public async Task PendingHandover_SendsTheOffer_LogsItAndAcksTheVenue()
    {
        Pending(Handover());
        Sends("99001");

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            _offers.Verify(o => o.SendAsync(
                It.Is<TradeOfferDraft>(d => d.Partner.SteamId64 == Buyer && d.Message == "market tracking hash"),
                It.IsAny<CancellationToken>()), Times.Once);
            _venue.Verify(v => v.AckHandoverAsync(new TradeOfferId("99001"), "Cs2", It.IsAny<CancellationToken>()), Times.Once);
            Assert.That(_logged.Single().TradeOfferId, Is.EqualTo("99001"));
            Assert.That(_logged.Single().Direction, Is.EqualTo("out"));
        }
    }

    // The venue reports trade_id 0 for a p2p offer, so the confirmation engine can never match one we created. Steam handed
    // the id back in the response to our own send, so this path confirms it itself - and records that it was automatic.
    [Test]
    public async Task SentOffer_IsConfirmedByThisPath_AndRecordedAsAuto()
    {
        Pending(Handover());
        Sends("99001");

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            _confirmations.Verify(c => c.ConfirmAsync(
                It.Is<PendingConfirmation>(p => p.CreatorId == "99001"), It.IsAny<CancellationToken>()), Times.Once);
            Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Confirmed));
            Assert.That(_logged.Single().Resolution, Is.EqualTo(TradeResolution.Auto));
        }
    }

    // A delivery we send and confirm ourselves still deserves Steam's own wording: the partner's persona, "you will give
    // up ..." naming the actual item, and the avatar. The placeholder written when the offer was created has to be
    // replaced in place - one row, one confirmation, just better words.
    [Test]
    public async Task ConfirmedOffer_KeepsSteamsOwnWordingAndAvatar()
    {
        Confirms(
            headline: "sixtiesinsects9x",
            summary: ["You will give up your AWP | Safari Mesh, You will receive nothing"],
            icon: "https://avatars.steamstatic.com/abc.jpg");
        Pending(Handover());
        Sends("99001");

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_logged.Single().Headline, Is.EqualTo("sixtiesinsects9x"));
            Assert.That(
                _logged.Single().Summary,
                Is.EqualTo("You will give up your AWP | Safari Mesh, You will receive nothing"));
            Assert.That(_logged.Single().Icon, Is.EqualTo("https://avatars.steamstatic.com/abc.jpg"));
            _confirmations.Verify(
                c => c.ConfirmAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>()), Times.Once);
        }
    }

    // Steam can lag its own confirmation list, so the row exists before its wording does. The placeholder has to name the
    // trade well enough to be recognised in the meantime.
    [Test]
    public async Task OfferNotYetConfirmable_StillDescribesTheDelivery()
    {
        _confirmations.Setup(c => c.FetchPendingAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        Pending(Handover());
        Sends("99001");

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_logged.Single().Headline, Is.EqualTo("Delivering a sold item"));
            Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.OfferCreated));
        }
    }

    // The bug that sent five offers to one buyer for one item: the venue lists a sold item until it actually moves, so
    // "still pending" is not permission to send again.
    [Test]
    public async Task SecondCycle_WithTheOfferAlreadyOutAndConfirmed_SendsNothingNew()
    {
        Pending(Handover());
        Sends("99001");
        var coordinator = Build();

        await coordinator.RunAsync();
        await coordinator.RunAsync();
        await coordinator.RunAsync();

        _offers.Verify(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // Steam can lag its own confirmation list. The retry must confirm the offer we already sent, never mint a second one.
    [Test]
    public async Task ConfirmationNotListedYet_RetriesTheConfirmation_WithoutSendingAgain()
    {
        Pending(Handover());
        Sends("99001");
        _confirmations.Setup(c => c.FetchPendingAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var coordinator = Build();

        await coordinator.RunAsync();
        var afterSend = _logged.Single().Status;
        Confirms("99001");
        await coordinator.RunAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterSend, Is.EqualTo(TradeStatus.OfferCreated));
            _offers.Verify(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()), Times.Once);
            Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Confirmed));
        }
    }

    // A buyer who has not accepted inside the window is not going to, and their trade token may have gone stale - so the
    // old offer is cancelled before a fresh template is sent, rather than left up beside it.
    [Test]
    public async Task OfferUnacceptedPastTheRetryWindow_IsCancelledAndResent()
    {
        Pending(Handover());
        Sends("99001");
        await _outstanding.RememberAsync([555], new TradeOfferId("99001"), DateTimeOffset.UtcNow - OutstandingDeliveries.RetryAfter);

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            _offers.Verify(o => o.CancelAsync(new TradeOfferId("99001"), It.IsAny<CancellationToken>()), Times.Once);
            _offers.Verify(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()), Times.Once);
        }
    }

    // Claimed for the duration so the five-second confirmation poller cannot file our own in-flight delivery for review,
    // and released afterwards so a later confirmation for the same id still reaches the user.
    [Test]
    public async Task OwnOffer_IsNotLeftClaimedAfterConfirming()
    {
        Pending(Handover());
        Sends("99001");

        await Build().RunAsync();

        Assert.That(_selfHandled.IsClaimed("99001"), Is.False);
    }

    // Sending needs only a web session; the authenticator is what lets us confirm *for* the user. Steam raises the mobile
    // confirmation either way and the user can approve it in the Steam app, so the sale still completes - refusing to send
    // is the worse outcome, because the sale is already made and the venue is waiting for the item.
    [Test]
    public async Task AuthenticatorNotLinked_StillSends_AndAsksTheUserToConfirm()
    {
        NoAuthenticator();
        Pending(Handover());
        Sends("99001");

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            _offers.Verify(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()), Times.Once);
            Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.AwaitingConfirm));
            Assert.That(TradeStatus.AwaitsSteam(_logged.Single().Status), Is.True);
        }
    }

    // The offer is already out, so a second cycle must not send another one just because we still cannot confirm it.
    [Test]
    public async Task AuthenticatorNotLinked_DoesNotSendTwice()
    {
        NoAuthenticator();
        Pending(Handover());
        Sends("99001");
        var coordinator = Build();

        await coordinator.RunAsync();
        await coordinator.RunAsync();

        _offers.Verify(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // No identity secret stored, which is how a confirmation list reads when the authenticator lives only on the phone.
    private void NoAuthenticator()
    {
        _confirmations.Setup(c => c.IsReadyAsync(It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _confirmations.Setup(c => c.FetchPendingAsync(It.IsAny<CancellationToken>())).ReturnsAsync((IReadOnlyList<PendingConfirmation>?)null);
    }

    [Test]
    public async Task DryRun_SendsNothingAndLogsNothing()
    {
        _policy.SetDryRun(true);
        Pending(Handover());
        Sends();

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            _offers.Verify(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.That(_logged, Is.Empty);
        }
    }

    // The failure that started all this: a sale the bot could not deliver must reach the user, not just the log.
    [Test]
    public async Task SteamRefusesTheOffer_NotifiesTheUser_AndWritesNoOfferRow()
    {
        Pending(Handover());
        _offers.Setup(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(TradeOfferSendResult.Rejected("That user's inventory is private."));

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            _desktop.Verify(d => d.Notify(It.IsAny<string>(), It.Is<string>(b => b.Contains("private"))), Times.Once);
            Assert.That(_logged.Single().Summary, Does.Contain("private"));
        }
    }

    // A refusal Steam actually stated is a standing reason the user has to act on, so it leaves a row behind: a desktop
    // notification is gone the moment it is dismissed. Keyed by asset, so a second refusal updates it rather than
    // stacking another one beside it.
    [Test]
    public async Task SteamRefusesTheOffer_LeavesAVisibleRowAndStopsResendingEveryCycle()
    {
        Pending(Handover());
        _offers.Setup(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(TradeOfferSendResult.Rejected("Steam refused the offer. Remove the Steam Market listing."));
        var coordinator = Build();

        await coordinator.RunAsync();
        await coordinator.RunAsync();

        using (Assert.EnterMultipleScope())
        {
            _offers.Verify(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()), Times.Once);
            Assert.That(_logged, Has.Count.EqualTo(1));
            Assert.That(_logged[0].Status, Is.EqualTo(TradeStatus.Failed));
            Assert.That(_logged[0].Summary, Does.Contain("Steam Market listing"));
        }
    }

    // The catch around the send takes every exception there is, so it must not claim to know why. A send that never got
    // an answer is recoverable next cycle - treating it as a refusal would back off for five minutes and tell the user
    // to go fix a Steam listing because their connection blipped.
    [Test]
    public async Task SendThrows_IsTreatedAsTransient_NoRowNoNotificationAndRetriedNextCycle()
    {
        Pending(Handover());
        _offers.Setup(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("connection reset"));
        var coordinator = Build();

        await coordinator.RunAsync();
        await coordinator.RunAsync();

        using (Assert.EnterMultipleScope())
        {
            _offers.Verify(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
            _desktop.Verify(d => d.Notify(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            Assert.That(_logged, Is.Empty);
        }
    }

    // A missing web session is recoverable on the next cycle, so it must not be recorded as a failed delivery.
    [Test]
    public async Task NoSteamSession_IsSilentAndLeavesTheSaleForTheNextCycle()
    {
        Pending(Handover());
        _offers.Setup(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TradeOfferSendResult?)null);

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_logged, Is.Empty);
            _desktop.Verify(d => d.Notify(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }
    }

    // The item is already promised to the buyer once Steam accepted the send, so a venue that refuses the bookkeeping ack
    // must not roll the delivery back or drop its row.
    [Test]
    public async Task VenueRefusesTheAck_KeepsTheDeliveryAndItsRow()
    {
        Pending(Handover());
        Sends("99002");
        _venue.Setup(v => v.AckHandoverAsync(It.IsAny<TradeOfferId>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("market down"));

        await Build().RunAsync();

        Assert.That(_logged.Single().TradeOfferId, Is.EqualTo("99002"));
    }

    // A refused cancel usually means the buyer just accepted. Sending anyway would leave them holding two offers for one
    // item, which is the pile-up the ledger exists to prevent.
    [Test]
    public async Task StaleOfferThatWillNotCancel_IsNotReplaced()
    {
        Pending(Handover());
        Sends("99002");
        await _outstanding.RememberAsync([555], new TradeOfferId("99001"), DateTimeOffset.UtcNow - OutstandingDeliveries.RetryAfter);
        _offers.Setup(o => o.CancelAsync(It.IsAny<TradeOfferId>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await Build().RunAsync();

        _offers.Verify(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // Steam refuses a send for standing reasons - a private inventory, a dead token - and the venue keeps listing the sale
    // either way, so an unbacked-off retry notified the user every cycle about a failure they had already seen.
    [Test]
    public async Task RefusedSend_IsNotRetriedOrRenotifiedEveryCycle()
    {
        Pending(Handover());
        _offers.Setup(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(TradeOfferSendResult.Rejected("That user's inventory is private."));
        var coordinator = Build();

        await coordinator.RunAsync();
        await coordinator.RunAsync();
        await coordinator.RunAsync();

        using (Assert.EnterMultipleScope())
        {
            _offers.Verify(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()), Times.Once);
            _desktop.Verify(d => d.Notify(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }
    }

    // Steam refuses a cancel routinely - most often because the buyer just accepted - and it says so with a status and an
    // HTML body. Left to escape, that throw skipped every sale behind this one *and* the confirmation pass that runs after
    // this coordinator, which is the time-critical half of Sending.
    [Test]
    public async Task CancelThatThrows_DoesNotStrandTheSalesBehindIt()
    {
        Pending(Handover(), Handover(556));
        Sends("99002");
        await _outstanding.RememberAsync([555], new TradeOfferId("99001"), DateTimeOffset.UtcNow - OutstandingDeliveries.RetryAfter);
        _offers.Setup(o => o.CancelAsync(It.IsAny<TradeOfferId>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Steam answered 400"));
        var coordinator = Build();

        await Assert.ThatAsync(() => coordinator.RunAsync(), Throws.Nothing);

        _offers.Verify(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // The refusal row is keyed on the asset because no offer exists yet to key it on. Once the retry gets a real offer id
    // that row has been superseded - left behind, the log showed a permanent failure beside the delivery that worked.
    [Test]
    public async Task DeliveryThatSucceedsAfterARefusal_RetiresTheFailedRow()
    {
        Pending(Handover());
        _offers.Setup(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(TradeOfferSendResult.Rejected("That user's inventory is private."));
        var coordinator = Build();
        await coordinator.RunAsync();

        await _outstanding.RememberRefusalAsync([555], DateTimeOffset.UtcNow - OutstandingDeliveries.FailureBackoff);
        Sends("99001");
        await coordinator.RunAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_logged.Select(l => l.TradeOfferId), Does.Not.Contain("delivery:555"));
            Assert.That(_logged.Select(l => l.TradeOfferId), Does.Contain("99001"));
            Assert.That(_logged.Where(l => l.Status == TradeStatus.Failed), Is.Empty);
        }
    }

    // Each of the venue's sub-venues is its own host, so an ack sent to the wrong one is silently lost and that venue keeps
    // waiting for an item it has already been given.
    [Test]
    public async Task Ack_GoesBackToTheSubVenueThatIssuedTheTemplate()
    {
        Pending(Handover(operatorRef: "Dota2"));
        Sends("99001");

        await Build().RunAsync();

        _venue.Verify(v => v.AckHandoverAsync(new TradeOfferId("99001"), "Dota2", It.IsAny<CancellationToken>()), Times.Once);
    }

    // The adapter drops an empty template, but the port allows one, and an unguarded index took the whole queue down.
    [Test]
    public async Task HandoverWithNoItems_IsSkippedWithoutTakingTheQueueDown()
    {
        Pending(
            new PendingHandover(new TradeOfferDraft(SteamAccount.FromEither(Buyer), "tok3n", "hash", []), "Cs2"),
            Handover(556));
        Sends("99001");

        await Build().RunAsync();

        _offers.Verify(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // The venue can group two of a buyer's purchases into one template; tracking only the first left the second re-sendable.
    [Test]
    public async Task EveryAssetInAnOffer_IsRemembered()
    {
        var draft = new TradeOfferDraft(
            SteamAccount.FromEither(Buyer),
            "tok3n",
            "hash",
            [new TradeOfferAsset(730, 2, 555), new TradeOfferAsset(730, 2, 556)]);
        Pending(new PendingHandover(draft, "Cs2"));
        Sends("99001");

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await _outstanding.FindAsync([555]), Is.Not.Null);
            Assert.That(await _outstanding.FindAsync([556]), Is.Not.Null);
        }
    }

    [Test]
    public async Task VenueCannotListHandovers_DegradesWithoutThrowing()
    {
        _venue.Setup(v => v.GetPendingHandoversAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("market down"));

        await Build().RunAsync();

        Assert.That(_logged, Is.Empty);
    }

    [Test]
    public async Task EveryPendingSale_IsDelivered()
    {
        Pending(Handover(1), Handover(2), Handover(3));
        Sends();

        await Build().RunAsync();

        _offers.Verify(o => o.SendAsync(It.IsAny<TradeOfferDraft>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    private static ProfileLabel SingleProfile()
    {
        var profile = Profile.Create("Default", DateTimeOffset.UnixEpoch);
        var profiles = new Mock<IProfileStore>();
        profiles.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([profile]);
        var scope = new ProfileScope();
        scope.SwitchTo(profile.Id);
        return new ProfileLabel(profiles.Object, scope);
    }

    private static ISettingsStore NotificationSettings()
    {
        var store = new Mock<ISettingsStore>();
        store.Setup(s => s.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new SkinAuto.Client.Domain.Settings());
        return store.Object;
    }

    // The real store is EF over the profile-owned table; these tests are about the coordinator's decisions, and
    // OutstandingDeliveriesTests covers the persistence itself against the real database.
    private sealed class InMemoryDeliveryAttempts : IDeliveryAttemptStore
    {
        private readonly Dictionary<long, DeliveryAttempt> _rows = [];

        public Task<IReadOnlyList<DeliveryAttempt>> FindAsync(
            IReadOnlyList<long> assets, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DeliveryAttempt>>(
                [.. assets.Where(_rows.ContainsKey).Select(a => _rows[a])]);

        public Task UpsertAsync(IReadOnlyList<DeliveryAttempt> attempts, CancellationToken cancellationToken = default)
        {
            foreach (var attempt in attempts)
            {
                _rows[attempt.AssetId] = attempt;
            }

            return Task.CompletedTask;
        }

        public Task DeleteAsync(IReadOnlyList<long> assets, CancellationToken cancellationToken = default)
        {
            foreach (var asset in assets)
            {
                _rows.Remove(asset);
            }

            return Task.CompletedTask;
        }

        public Task PruneAsync(DateTimeOffset before, CancellationToken cancellationToken = default)
        {
            foreach (var asset in _rows.Where(r => r.Value.SentAt < before || r.Value.RefusedAt < before).Select(r => r.Key).ToList())
            {
                _rows.Remove(asset);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class TogglePolicy : IConfirmationSendPolicy
    {
        private bool _dryRun = true;

        public bool CanToggle => true;

        public bool DryRun => _dryRun;

        public void SetDryRun(bool value) => _dryRun = value;
    }
}