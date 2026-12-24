using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Tests.Sending;

public class TradeNotifierTests
{
    private const string Hash = "AWP | Dragon Lore (Field-Tested)";

    [Test]
    public async Task Sold_WithoutAutoConfirm_TellsUserToApproveOnPhone()
    {
        var (notifier, notifications) = Notifier(autoConfirms: false);

        await notifier.SoldAsync(OperatorId.Tm, Hash, 8615m);

        notifications.Verify(n => n.Notify("Item sold", It.Is<string>(b => b.Contains("on your phone"))), Times.Once);
    }

    [Test]
    public async Task Sold_WithAutoConfirm_IsNotNotified()
    {
        var (notifier, notifications) = Notifier(autoConfirms: true);

        await notifier.SoldAsync(OperatorId.Tm, Hash, 8615m);
        await notifier.PurchasedAsync(OperatorId.Tm, Hash, 1m);

        notifications.Verify(n => n.Notify(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    // Every profile trades at once, so "bought X" with nothing to say which account it landed in is a notification the
    // user cannot act on.
    [Test]
    public async Task Sold_WithSeveralProfiles_NamesTheOneItHappenedIn()
    {
        var (notifier, notifications) = Notifier(autoConfirms: false, TestProfiles.Label(["Main", "Second"], viewing: 1));

        await notifier.SoldAsync(OperatorId.Tm, Hash, 1m);

        notifications.Verify(n => n.Notify("Item sold · Second", It.IsAny<string>()), Times.Once);
    }

    [Test]
    public async Task Purchased_IncludesItemAndPrice()
    {
        var (notifier, notifications) = Notifier(autoConfirms: false);

        await notifier.PurchasedAsync(OperatorId.Tm, Hash, 12.31m);

        notifications.Verify(n => n.Notify("Item bought", It.Is<string>(b => b.Contains(Hash) && b.Contains("12.31"))), Times.Once);
    }

    // The Steam Market settles in the wallet and the inventory: there is no trade offer or phone approval to ask for.
    [Test]
    public async Task SteamMarketTrade_IsNotNotified()
    {
        var (notifier, notifications) = Notifier(autoConfirms: false);

        await notifier.SoldAsync(OperatorId.Steam, Hash, 1m);
        await notifier.PurchasedAsync(OperatorId.Steam, Hash, 1m);

        notifications.Verify(n => n.Notify(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    // A notification rides on a trading pass; failing to build one must not fail the pass that just recorded the trade.
    [Test]
    public async Task SettingsUnreadable_DoesNotThrow()
    {
        var store = new Mock<ISettingsStore>();
        store.Setup(s => s.GetAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("database is locked"));
        var notifications = new Mock<IDesktopNotifier>();
        var notifier = new TradeNotifier(
            notifications.Object, new Mock<ISteamConfirmations>().Object, store.Object, TestProfiles.Only(), NullLogger<TradeNotifier>.Instance);

        await notifier.PurchasedAsync(OperatorId.Tm, Hash, 1m);

        notifications.Verify(n => n.Notify(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task AutoConfirmStateUnknown_FallsBackToTheActionableMessage()
    {
        var confirmations = new Mock<ISteamConfirmations>();
        confirmations.Setup(c => c.IsReadyAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException());
        var notifications = new Mock<IDesktopNotifier>();

        await new TradeNotifier(notifications.Object, confirmations.Object, EnabledSettings(), TestProfiles.Only(), NullLogger<TradeNotifier>.Instance)
            .SoldAsync(OperatorId.Tm, Hash, 1m);

        notifications.Verify(n => n.Notify(It.IsAny<string>(), It.Is<string>(b => b.Contains("on your phone"))), Times.Once);
    }

    private static (TradeNotifier, Mock<IDesktopNotifier>) Notifier(bool autoConfirms, ProfileLabel? label = null)
    {
        var confirmations = new Mock<ISteamConfirmations>();
        confirmations.Setup(c => c.IsReadyAsync(It.IsAny<CancellationToken>())).ReturnsAsync(autoConfirms);
        var notifications = new Mock<IDesktopNotifier>();
        return (new TradeNotifier(notifications.Object, confirmations.Object, EnabledSettings(), label ?? TestProfiles.Only(), NullLogger<TradeNotifier>.Instance), notifications);
    }

    private static ISettingsStore EnabledSettings() => Settings(notificationsEnabled: true);

    private static ISettingsStore Settings(bool notificationsEnabled)
    {
        var domain = new SkinAuto.Client.Domain.Settings();
        domain.Update("en", verboseActivity: false, activityCollapsed: true, notificationsEnabled, keepRunningOnClose: true);
        var store = new Mock<ISettingsStore>();
        store.Setup(s => s.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(domain);
        return store.Object;
    }

    [Test]
    public async Task NotificationsDisabled_NothingIsShown()
    {
        var confirmations = new Mock<ISteamConfirmations>();
        confirmations.Setup(c => c.IsReadyAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var notifications = new Mock<IDesktopNotifier>();
        var notifier = new TradeNotifier(
            notifications.Object, confirmations.Object, Settings(notificationsEnabled: false), TestProfiles.Only(), NullLogger<TradeNotifier>.Instance);

        await notifier.SoldAsync(OperatorId.Tm, Hash, 1m);
        await notifier.HeldForReviewAsync(ConfirmationKind.Market);

        notifications.Verify(n => n.Notify(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }
}