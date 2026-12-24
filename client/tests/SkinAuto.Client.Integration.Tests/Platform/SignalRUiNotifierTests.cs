using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Infrastructure.Realtime;

namespace SkinAuto.Client.Integration.Tests.Platform;

public class SignalRUiNotifierTests
{
    private static readonly Guid Viewed = Guid.NewGuid();
    private static readonly TimeSpan PushWindow = TimeSpan.FromMilliseconds(250);

    private FakeTimeProvider _time = null!;
    private Mock<IUpdatesClient> _clients = null!;
    private int _viewedReads;

    [SetUp]
    public void SetUp()
    {
        _time = new FakeTimeProvider();
        _clients = new Mock<IUpdatesClient>();
        _clients.Setup(c => c.ProfilesChanged()).Returns(Task.CompletedTask);
        _clients.Setup(c => c.BotStatusChanged()).Returns(Task.CompletedTask);
        _clients.Setup(c => c.BuyItemsChanged()).Returns(Task.CompletedTask);
        _clients.Setup(c => c.SellItemsChanged()).Returns(Task.CompletedTask);
        _viewedReads = 0;
    }

    // A reconcile tick writes one log per sold item, so a batch of sales raised a notification each. Uncoalesced that is
    // a broadcast and a client refetch per sale; only the last one carries information the others do not.
    [Test]
    public async Task BotStatusChanged_FiredRepeatedly_PushesOnce_WhenTheWindowCloses()
    {
        var notifier = Build();

        for (var i = 0; i < 5; i++)
        {
            notifier.BotStatusChanged(Viewed);
        }

        _time.Advance(PushWindow - TimeSpan.FromTicks(1));
        var beforeTheWindow = _clients.Invocations.Count;
        _time.Advance(TimeSpan.FromTicks(1));
        await UntilAsync(() => Calls(nameof(IUpdatesClient.BotStatusChanged)) == 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(beforeTheWindow, Is.Zero);
            _clients.Verify(c => c.BotStatusChanged(), Times.Once);
            _clients.Verify(c => c.ProfilesChanged(), Times.Once);
        }
    }

    // The window restarts on each change: a change just before it closes pushes the trailing state, not the earlier one.
    [Test]
    public async Task BotStatusChanged_ALaterChange_RestartsTheWindow()
    {
        var notifier = Build();

        notifier.BotStatusChanged(Viewed);
        _time.Advance(PushWindow / 2);
        notifier.BotStatusChanged(Viewed);
        _time.Advance(PushWindow / 2);
        var afterTheFirstWindow = _clients.Invocations.Count;
        _time.Advance(PushWindow / 2);
        await UntilAsync(() => Calls(nameof(IUpdatesClient.BotStatusChanged)) == 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterTheFirstWindow, Is.Zero);
            _clients.Verify(c => c.BotStatusChanged(), Times.Once);
        }
    }

    // The signal says "re-read", so it must still arrive for a lone change - coalescing may not swallow the trailing one.
    [Test]
    public async Task BotStatusChanged_FiredOnce_StillPushes()
    {
        var notifier = Build();

        notifier.BotStatusChanged(Viewed);
        _time.Advance(PushWindow);
        await UntilAsync(() => Calls(nameof(IUpdatesClient.BotStatusChanged)) == 1);

        _clients.Verify(c => c.BotStatusChanged(), Times.Once);
    }

    // Every profile trades at once, so a shared coalescing counter had a background profile's change cancel the unsent
    // push for the profile on screen - and then send nothing of its own, because it is not the viewed one.
    [Test]
    public async Task BotStatusChanged_ForAnotherProfileMidWindow_StillPushesForTheViewedOne()
    {
        var notifier = Build();

        notifier.BotStatusChanged(Viewed);
        notifier.BotStatusChanged(Guid.NewGuid());
        _time.Advance(PushWindow);
        await UntilAsync(() => Calls(nameof(IUpdatesClient.BotStatusChanged)) == 1 && _viewedReads == 2);

        using (Assert.EnterMultipleScope())
        {
            _clients.Verify(c => c.BotStatusChanged(), Times.Once);
            _clients.Verify(c => c.ProfilesChanged(), Times.Exactly(2));
        }
    }

    // Every profile trades at once, so the list needs telling either way - but the status signal would make the client
    // refetch a profile it is not looking at.
    [Test]
    public async Task BotStatusChanged_ForAProfileNotOnScreen_TellsTheListOnly()
    {
        var notifier = Build(viewing: Guid.NewGuid());

        notifier.BotStatusChanged(Viewed);
        _time.Advance(PushWindow);
        await UntilAsync(() => _viewedReads == 1);

        using (Assert.EnterMultipleScope())
        {
            _clients.Verify(c => c.ProfilesChanged(), Times.Once);
            _clients.Verify(c => c.BotStatusChanged(), Times.Never);
        }
    }

    // A fill writes the rule and the log in one pass; one topic's change must not cancel the other's unsent push.
    [Test]
    public async Task RuleChanges_AreCoalescedPerTopic_AndNeverTellTheProfileList()
    {
        var notifier = Build();

        for (var i = 0; i < 3; i++)
        {
            notifier.BuyItemsChanged(Viewed);
            notifier.SellItemsChanged(Viewed);
        }

        notifier.BotStatusChanged(Viewed);
        _time.Advance(PushWindow);
        await UntilAsync(() => _clients.Invocations.Count == 4);

        using (Assert.EnterMultipleScope())
        {
            _clients.Verify(c => c.BuyItemsChanged(), Times.Once);
            _clients.Verify(c => c.SellItemsChanged(), Times.Once);
            _clients.Verify(c => c.BotStatusChanged(), Times.Once);
            _clients.Verify(c => c.ProfilesChanged(), Times.Once);
        }
    }

    [Test]
    public async Task RuleChanges_ForAProfileNotOnScreen_AreNotPushed()
    {
        var notifier = Build(viewing: Guid.NewGuid());

        notifier.BuyItemsChanged(Viewed);
        notifier.SellItemsChanged(Viewed);
        _time.Advance(PushWindow);
        await UntilAsync(() => _viewedReads == 2);

        Assert.That(_clients.Invocations, Is.Empty);
    }

    // The SPA has a slow poll to fall back on, so a dropped push is logged and swallowed rather than surfacing in the
    // engine that raised it.
    [Test]
    public async Task APushThatFails_IsSwallowed()
    {
        _clients.Setup(c => c.ActivityChanged()).ThrowsAsync(new InvalidOperationException("hub gone"));
        var notifier = Build();

        Assert.DoesNotThrow(notifier.ActivityChanged);
        await UntilAsync(() => Calls(nameof(IUpdatesClient.ActivityChanged)) == 1);
    }

    [Test]
    public async Task OtherSignals_AreSentAtOnce()
    {
        _clients.Setup(c => c.ActivityChanged()).Returns(Task.CompletedTask);
        _clients.Setup(c => c.BalanceChanged()).Returns(Task.CompletedTask);
        _clients.Setup(c => c.SteamStatusChanged()).Returns(Task.CompletedTask);
        _clients.Setup(c => c.UpdateChanged()).Returns(Task.CompletedTask);
        var notifier = Build();

        notifier.ActivityChanged();
        notifier.BalanceChanged();
        notifier.SteamStatusChanged();
        notifier.UpdateChanged();
        await UntilAsync(() => _clients.Invocations.Count == 4);

        using (Assert.EnterMultipleScope())
        {
            _clients.Verify(c => c.ActivityChanged(), Times.Once);
            _clients.Verify(c => c.BalanceChanged(), Times.Once);
            _clients.Verify(c => c.SteamStatusChanged(), Times.Once);
            _clients.Verify(c => c.UpdateChanged(), Times.Once);
        }
    }

    private SignalRUiNotifier Build(Guid? viewing = null)
    {
        var hub = new Mock<IHubContext<UpdatesHub, IUpdatesClient>>();
        var all = new Mock<IHubClients<IUpdatesClient>>();
        all.SetupGet(c => c.All).Returns(_clients.Object);
        hub.SetupGet(h => h.Clients).Returns(all.Object);

        var viewed = new Mock<IViewedProfile>();
        viewed.SetupGet(v => v.Current).Returns(viewing ?? Viewed).Callback(() => Interlocked.Increment(ref _viewedReads));

        return new SignalRUiNotifier(hub.Object, viewed.Object, _time, NullLogger<SignalRUiNotifier>.Instance);
    }

    private int Calls(string method) => _clients.Invocations.Count(i => i.Method.Name == method);

    // The push runs on the continuation of the fake delay, so it lands just after Advance returns; this waits for the
    // observable end of it rather than for an amount of wall-clock time.
    private static async Task UntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(5, timeout.Token);
        }
    }
}