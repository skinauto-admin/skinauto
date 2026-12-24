using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Domain;
using SkinAuto.Client.Domain.Accounts;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Sending;

// The verify-confirm orchestration: confirm ONLY matched trades, only when live; hold everything else; fail closed.
public class ConfirmationCoordinatorTests
{
    private Mock<ISteamConfirmations> _confirmations = null!;
    private Mock<ITestVenue> _venue = null!;
    private TogglePolicy _policy = null!;
    private Mock<IDesktopNotifier> _desktop = null!;
    private List<TradeLog> _logged = null!;
    private SelfHandledConfirmations _selfHandled = null!;

    [SetUp]
    public void SetUp()
    {
        _confirmations = new Mock<ISteamConfirmations>();
        _confirmations.Setup(c => c.IsReadyAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _venue = TestVenue.Create();
        _venue.Setup(m => m.GetExpectedTradesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _policy = new TogglePolicy();
        _desktop = new Mock<IDesktopNotifier>();
        _logged = [];
        _selfHandled = new SelfHandledConfirmations();
    }

    private ConfirmationCoordinator Build()
    {
        var store = new Mock<ITradeLogStore>();
        store.Setup(s => s.UpsertAsync(It.IsAny<TradeLog>(), It.IsAny<CancellationToken>()))
            .Callback<TradeLog, CancellationToken>((log, _) =>
            {
                _logged.RemoveAll(t => t.TradeOfferId == log.TradeOfferId);
                _logged.Add(log);
            })
            .Returns(Task.CompletedTask);
        store.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _logged);
        return new ConfirmationCoordinator(
            _confirmations.Object,
            TestVenue.Registry(_venue.Object),
            _policy,
            store.Object,
            new TradeNotifier(_desktop.Object, _confirmations.Object, NotificationSettings(), SingleProfile(), NullLogger<TradeNotifier>.Instance),
            _selfHandled,
            NullLogger<ConfirmationCoordinator>.Instance);
    }

    private void Pending(params PendingConfirmation[] confirmations) =>
        _confirmations.Setup(c => c.FetchPendingAsync(It.IsAny<CancellationToken>())).ReturnsAsync(confirmations);

    private void ListUnavailable() =>
        _confirmations.Setup(c => c.FetchPendingAsync(It.IsAny<CancellationToken>())).ReturnsAsync((IReadOnlyList<PendingConfirmation>?)null);

    private void Expect(params ExpectedTrade[] trades) =>
        _venue.Setup(m => m.GetExpectedTradesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(trades);

    private void VenueThrows() =>
        _venue.Setup(m => m.GetExpectedTradesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("venue down"));

    private static PendingConfirmation Conf(string creatorId, string id = "c1") => new(id, SteamConfirmationType.Trade, creatorId, "n");

    private static PendingConfirmation MarketConf(string creatorId) =>
        new("c1", "12", creatorId, "n", "Community Market", ["Purchase confirmation needed"], "https://icon");

    private static ExpectedTrade Trade(string offerId) => new(offerId, "bot1", TradeDirection.In, OperatorId.Tm);

    private static PendingConfirmation AgedConf(string creatorId, TimeSpan age, string type = SteamConfirmationType.MarketListing) =>
        new("c1", type, creatorId, "n", "Community Market", null, null, DateTimeOffset.UtcNow - age);

    // The bug this exists for: sellitem creates the confirmation, and the listing id it has to be claimed under is only
    // known one HTTP round-trip later. A poller landing in that gap used to notify the user about the bot's own listing
    // and then retire the row as Expired when the adapter confirmed it.
    [Test]
    public async Task Unmatched_WhileTheBotIsMidWrite_IsLeftForTheNextCycle()
    {
        _policy.SetDryRun(false);
        Pending(AgedConf("551284002488825404", TimeSpan.FromSeconds(2)));
        using var writing = _selfHandled.Writing();

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_logged, Is.Empty);
            _desktop.Verify(d => d.Notify(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }
    }

    // A write that finished after the list was read may have created, confirmed and released one of its confirmations in
    // between - this list cannot tell, the next one can.
    [Test]
    public async Task Unmatched_AWriteEndedAfterTheListWasRead_IsLeftForTheNextCycle()
    {
        _policy.SetDryRun(false);
        _confirmations.Setup(c => c.FetchPendingAsync(It.IsAny<CancellationToken>()))
            .Callback(() => _selfHandled.Writing().Dispose())
            .ReturnsAsync([AgedConf("551284002488825404", TimeSpan.FromSeconds(2))]);

        await Build().RunAsync();

        Assert.That(_logged, Is.Empty);
    }

    // A purchase made by hand used to wait a full minute before the user could see it.
    [Test]
    public async Task Unmatched_NothingMidWrite_IsHeldOnSight()
    {
        _policy.SetDryRun(false);
        Pending(AgedConf("13129465543811937230", TimeSpan.FromSeconds(1), SteamConfirmationType.MarketPurchase));

        await Build().RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.UnmatchedHeld));
    }

    // Back-to-back writes must not defer a real confirmation for ever.
    [Test]
    public async Task Unmatched_MidWriteButAMinuteOld_IsHeld()
    {
        _policy.SetDryRun(false);
        Pending(AgedConf("551284002488825404", TimeSpan.FromMinutes(1)));
        using var writing = _selfHandled.Writing();

        await Build().RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.UnmatchedHeld));
    }

    // The venue never reports a p2p offer's id, so the bot's own delivery cannot match; the delivery pass confirms it on
    // its slower cadence. AwaitingConfirm is what a delivery pass leaves when it could not read the list.
    [TestCase(TradeStatus.OfferCreated)]
    [TestCase(TradeStatus.AwaitingConfirm)]
    public async Task Unmatched_ADeliveryWeSent_IsLeftForTheDeliveryPass(string status)
    {
        _policy.SetDryRun(false);
        _logged.Add(new TradeLog { TradeOfferId = "777", Status = status });
        Pending(AgedConf("777", TimeSpan.FromSeconds(30), SteamConfirmationType.Trade));

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_logged.Single().Status, Is.EqualTo(status));
            _desktop.Verify(d => d.Notify(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }
    }

    // A delivery pass that stalls for good - the venue failing, or no longer listing the sale - must not leave the user's
    // item sitting unconfirmed with nobody asked.
    [Test]
    public async Task Unmatched_ADeliveryWeSent_PastTheBackstop_IsHeld()
    {
        _policy.SetDryRun(false);
        _logged.Add(new TradeLog { TradeOfferId = "777", Status = TradeStatus.OfferCreated });
        Pending(AgedConf("777", TimeSpan.FromMinutes(1), SteamConfirmationType.Trade));

        await Build().RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.UnmatchedHeld));
    }

    // With no age to bound a deferral by, it is held as it always was rather than deferred for as long as writes continue.
    [Test]
    public async Task Unmatched_MidWriteWithNoCreationTime_IsHeld()
    {
        _policy.SetDryRun(false);
        Pending(MarketConf("551284002488825404"));
        using var writing = _selfHandled.Writing();

        await Build().RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.UnmatchedHeld));
    }

    // Steam can keep listing a confirmation for a moment after the user answered it in the app.
    [TestCase(TradeStatus.Confirmed)]
    [TestCase(TradeStatus.Cancelled)]
    public async Task Unmatched_AnsweredInTheApp_IsNeitherHeldNorNotified(string status)
    {
        _policy.SetDryRun(false);
        _logged.Add(new TradeLog { TradeOfferId = "551284002488825404", Status = status, Resolution = TradeResolution.Manual });
        Pending(AgedConf("551284002488825404", TimeSpan.FromMinutes(2)));

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_logged.Single().Status, Is.EqualTo(status));
            _desktop.Verify(d => d.Notify(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }
    }

    // An approval Steam refused leaves the confirmation listed, and the user needs it back in front of them to retry.
    [Test]
    public async Task Unmatched_AManualApprovalThatFailed_IsHeldAgain()
    {
        _policy.SetDryRun(false);
        _logged.Add(new TradeLog { TradeOfferId = "551284002488825404", Status = TradeStatus.Failed, Resolution = TradeResolution.Manual });
        Pending(AgedConf("551284002488825404", TimeSpan.FromMinutes(2)));

        await Build().RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.UnmatchedHeld));
    }

    // Deferring only ever delays a hold. A trade the venue already vouches for is confirmed on sight, mid-write or not.
    [Test]
    public async Task Matched_MidWrite_IsConfirmedImmediately()
    {
        _policy.SetDryRun(false);
        Pending(AgedConf("777", TimeSpan.FromSeconds(1), SteamConfirmationType.Trade));
        using var writing = _selfHandled.Writing();
        Expect(Trade("777"));
        _confirmations.Setup(c => c.ConfirmAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        await Build().RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Confirmed));
    }

    // Steam does not always send creation_time. The age is only the backstop, so with nothing mid-write it is held as usual.
    [Test]
    public async Task UnmatchedWithNoCreationTime_IsHeldAsBefore()
    {
        _policy.SetDryRun(false);
        Pending(MarketConf("551284002488825404"));

        await Build().RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.UnmatchedHeld));
    }

    [Test]
    public async Task Match_Live_ConfirmsAndLogsConfirmed()
    {
        _policy.SetDryRun(false);
        Pending(Conf("777"));
        Expect(Trade("777"));
        _confirmations.Setup(c => c.ConfirmAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        await Build().RunAsync();

        _confirmations.Verify(c => c.ConfirmAsync(It.Is<PendingConfirmation>(p => p.CreatorId == "777"), It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Confirmed));
        Assert.That(_logged.Single().Resolution, Is.EqualTo(TradeResolution.Auto));
    }

    // An adapter that asked Steam for a confirmation and is confirming it itself has already proved it initiated the
    // thing - it holds the id Steam quoted back. Filing that for review would ask the user to vouch for an order the bot
    // placed a second ago, and the poller runs every five seconds, so the window is real.
    [Test]
    public async Task SelfHandledConfirmation_IsLeftAloneRatherThanHeld()
    {
        _policy.SetDryRun(false);
        Pending(MarketConf("777"));
        _selfHandled.Claim("c1");

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_logged, Is.Empty);
            _confirmations.Verify(c => c.ConfirmAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    // Released once the adapter is done with it, so a confirmation that outlives the write still reaches review.
    [Test]
    public async Task ReleasedConfirmation_IsHeldAgain()
    {
        _policy.SetDryRun(false);
        Pending(MarketConf("777"));
        _selfHandled.Claim("c1");
        _selfHandled.Release("c1");

        await Build().RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.UnmatchedHeld));
    }

    [Test]
    public async Task Unmatched_NeverConfirms_LogsHeld()
    {
        _policy.SetDryRun(false);
        Pending(Conf("999"));
        Expect(Trade("777"));

        await Build().RunAsync();

        _confirmations.Verify(c => c.ConfirmAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.UnmatchedHeld));
        Assert.That(_logged.Single().Resolution, Is.Null);
    }

    [Test]
    public async Task DryRun_MatchedButNotConfirmed_LogsAwaiting()
    {
        _policy.SetDryRun(true);
        Pending(Conf("777"));
        Expect(Trade("777"));

        await Build().RunAsync();

        _confirmations.Verify(c => c.ConfirmAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.AwaitingConfirm));
    }

    [Test]
    public async Task ConfirmReturnsFalse_LogsFailed()
    {
        _policy.SetDryRun(false);
        Pending(Conf("777"));
        Expect(Trade("777"));
        _confirmations.Setup(c => c.ConfirmAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await Build().RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Failed));
    }

    [Test]
    public async Task ConfirmThrows_LogsFailed_DoesNotBubble()
    {
        _policy.SetDryRun(false);
        Pending(Conf("777"));
        Expect(Trade("777"));
        _confirmations.Setup(c => c.ConfirmAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("boom"));

        await Build().RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Failed));
    }

    [Test]
    public async Task NotReady_NoOp()
    {
        _confirmations.Setup(c => c.IsReadyAsync(It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await Build().RunAsync();

        _confirmations.Verify(c => c.FetchPendingAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.That(_logged, Is.Empty);
    }

    [Test]
    public async Task NoPending_DoesNotQueryTheVenue()
    {
        Pending();

        await Build().RunAsync();

        _venue.Verify(m => m.GetExpectedTradesAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.That(_logged, Is.Empty);
    }

    // Only a trade confirmation can match an expected trade - a rate-limited venue used to hold up a market purchase too.
    [Test]
    public async Task OnlyMarketConfirmationsPending_DoesNotQueryTheVenue()
    {
        Pending(MarketConf("13129465543811937230"));

        await Build().RunAsync();

        _venue.Verify(m => m.GetExpectedTradesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    // What the lookup's own timeout surfaces as. It is not the cycle being stopped, so it degrades like any venue failure.
    [Test]
    public async Task VenueTimingOut_StillHandlesTheConfirmation()
    {
        _policy.SetDryRun(false);
        Pending(Conf("777"));
        _venue.Setup(m => m.GetExpectedTradesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new TaskCanceledException());

        await Build().RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.UnmatchedHeld));
    }

    // A venue that throws used to abort the whole cycle, so a Steam confirmation went unseen because market.csgo.com
    // could not be parsed. It must degrade to "no expected trades", which holds the confirmation for review.
    [Test]
    public async Task VenueThrowing_StillHandlesTheConfirmation()
    {
        _policy.SetDryRun(false);
        Pending(Conf("777"));
        VenueThrows();

        await Build().RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.UnmatchedHeld));
        _confirmations.Verify(c => c.ConfirmAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task ResolveHeld_Allow_ConfirmsAndLogsConfirmed()
    {
        Pending(Conf("777"));
        _confirmations.Setup(c => c.ConfirmAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var accepted = await Build().ResolveHeldAsync("777", allow: true);

        Assert.That(accepted, Is.True);
        _confirmations.Verify(c => c.ConfirmAsync(It.Is<PendingConfirmation>(p => p.CreatorId == "777"), It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Confirmed));
        Assert.That(_logged.Single().Resolution, Is.EqualTo(TradeResolution.Manual));
    }

    [Test]
    public async Task ResolveHeld_Deny_CancelsAndLogsCancelled()
    {
        Pending(Conf("777"));
        _confirmations.Setup(c => c.DenyAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var accepted = await Build().ResolveHeldAsync("777", allow: false);

        Assert.That(accepted, Is.True);
        _confirmations.Verify(c => c.DenyAsync(It.Is<PendingConfirmation>(p => p.CreatorId == "777"), It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Cancelled));
        Assert.That(_logged.Single().Resolution, Is.EqualTo(TradeResolution.Manual));
    }

    [Test]
    public async Task ResolveHeld_NotPending_ReturnsNull()
    {
        Pending(Conf("777"));

        Assert.That(await Build().ResolveHeldAsync("999", allow: true), Is.Null);
    }

    [Test]
    public async Task ResolveHeld_MarketConfirmation_ConfirmsAndRecordsKindAndHeadline()
    {
        Pending(MarketConf("2938944632025665330"));
        _confirmations.Setup(c => c.ConfirmAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var accepted = await Build().ResolveHeldAsync("2938944632025665330", allow: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.True);
            Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Confirmed));
            Assert.That(_logged.Single().Kind, Is.EqualTo(ConfirmationKind.Market));
            Assert.That(_logged.Single().Headline, Is.EqualTo("Community Market"));
        }
    }

    [Test]
    public async Task ResolveHeld_NonTradingConfirmationWithSameId_ReturnsNull()
    {
        Pending(new PendingConfirmation("c1", "6", "777", "n"));

        Assert.That(await Build().ResolveHeldAsync("777", allow: true), Is.Null);
        _confirmations.Verify(c => c.ConfirmAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task MarketConfirmation_IsHeldWithKindAndHeadline()
    {
        _policy.SetDryRun(false);
        Pending(MarketConf("2938944632025665330"));

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.UnmatchedHeld));
            Assert.That(_logged.Single().Kind, Is.EqualTo(ConfirmationKind.Market));
            Assert.That(_logged.Single().Headline, Is.EqualTo("Community Market"));
        }

        _confirmations.Verify(c => c.ConfirmAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task AccountSecurityConfirmation_NeverEntersTheLog()
    {
        Pending(new PendingConfirmation("c1", "6", "777", "n"));

        await Build().RunAsync();

        Assert.That(_logged, Is.Empty);
    }

    [Test]
    public async Task UnrecognisedConfirmation_IsHeldRatherThanHidden()
    {
        _policy.SetDryRun(false);
        Pending(new PendingConfirmation("c1", "11", "777", "n", "Something new"));

        await Build().RunAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.UnmatchedHeld));
            Assert.That(_logged.Single().Kind, Is.EqualTo(ConfirmationKind.Other));
        }
    }

    // A Steam hiccup is not evidence that anything vanished: retiring on it would wipe live confirmations.
    [Test]
    public async Task ListUnavailable_RetiresNothing()
    {
        _policy.SetDryRun(false);
        Pending(Conf("999"));
        Expect(Trade("777"));
        var coordinator = Build();
        await coordinator.RunAsync();

        ListUnavailable();
        await coordinator.RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.UnmatchedHeld));
    }

    [Test]
    public async Task ResolveHeld_ListUnavailable_ReturnsNullWithoutRetiring()
    {
        _policy.SetDryRun(false);
        Pending(Conf("999"));
        Expect(Trade("777"));
        var coordinator = Build();
        await coordinator.RunAsync();

        ListUnavailable();
        var accepted = await coordinator.ResolveHeldAsync("999", allow: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.Null);
            Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.UnmatchedHeld));
        }
    }

    [Test]
    public async Task Held_WhenSteamStopsListingIt_IsExpired()
    {
        _policy.SetDryRun(false);
        Pending(Conf("999"));
        Expect(Trade("777"));
        var coordinator = Build();
        await coordinator.RunAsync();

        Pending();
        await coordinator.RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Expired));
    }

    [Test]
    public async Task DryRunAwaitingConfirm_WhenSteamStopsListingIt_IsExpired()
    {
        _policy.SetDryRun(true);
        Pending(Conf("777"));
        Expect(Trade("777"));
        var coordinator = Build();
        await coordinator.RunAsync();
        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.AwaitingConfirm));

        Pending();
        await coordinator.RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Expired));
    }

    [Test]
    public async Task Expiry_LeavesAlreadyResolvedRowsAlone()
    {
        _policy.SetDryRun(false);
        Pending(Conf("777"));
        Expect(Trade("777"));
        _confirmations.Setup(c => c.ConfirmAsync(It.IsAny<PendingConfirmation>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var coordinator = Build();
        await coordinator.RunAsync();

        Pending();
        await coordinator.RunAsync();

        Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Confirmed));
    }

    [Test]
    public async Task ResolveHeld_NotPending_ExpiresTheStuckRow()
    {
        _policy.SetDryRun(false);
        Pending(Conf("999"));
        Expect(Trade("777"));
        var coordinator = Build();
        await coordinator.RunAsync();

        Pending();
        var accepted = await coordinator.ResolveHeldAsync("999", allow: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.Null);
            Assert.That(_logged.Single().Status, Is.EqualTo(TradeStatus.Expired));
        }
    }

    [Test]
    public async Task Held_NotifiesOnceAcrossPolls()
    {
        _policy.SetDryRun(false);
        Pending(Conf("999"));
        Expect(Trade("777"));

        var coordinator = Build();
        await coordinator.RunAsync();
        await coordinator.RunAsync();

        _desktop.Verify(n => n.Notify(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    // One profile, so nothing the notifier says is attributed to one - TradeNotifierTests covers the attribution itself.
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
        var domain = new SkinAuto.Client.Domain.Settings();
        domain.Update("en", verboseActivity: false, activityCollapsed: true, notificationsEnabled: true,
            keepRunningOnClose: true);
        var store = new Mock<ISettingsStore>();
        store.Setup(s => s.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(domain);
        return store.Object;
    }

    private sealed class TogglePolicy : IConfirmationSendPolicy
    {
        private bool _dryRun = true;

        public bool CanToggle => true;

        public bool DryRun => _dryRun;

        public void SetDryRun(bool value) => _dryRun = value;
    }
}