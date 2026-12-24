using Moq;
using SkinAuto.Client.Application.Bot.Commands;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Application.Tests.Bot.Commands;

public class SectionHandlerTests
{
    [Test]
    public async Task StartBuying_WhenReady_StartsBuying()
    {
        var state = StateMock();
        var handler = new StartBuyingHandler(Reader(state), state.Object, Purchases().Object, ReadyPreflight(), Clearance());

        await handler.HandleAsync();

        state.Verify(s => s.StartBuying(), Times.Once);
    }

    [Test]
    public void StartBuying_WhenPreflightFails_DoesNotStart()
    {
        var state = StateMock();
        var handler = new StartBuyingHandler(Reader(state), state.Object, Purchases().Object, BlockedPreflight(), Clearance());

        Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync());
        state.Verify(s => s.StartBuying(), Times.Never);
    }

    [Test]
    public async Task StartSelling_WhenReady_StartsSelling()
    {
        var state = StateMock();
        var handler = new StartSellingHandler(Reader(state), state.Object, Purchases().Object, ReadyPreflight(), Clearance());

        await handler.HandleAsync();

        state.Verify(s => s.StartSelling(), Times.Once);
    }

    [Test]
    public void StartSelling_WhenPreflightFails_DoesNotStart()
    {
        var state = StateMock();
        var handler = new StartSellingHandler(Reader(state), state.Object, Purchases().Object, BlockedPreflight(), Clearance());

        Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync());
        state.Verify(s => s.StartSelling(), Times.Never);
    }

    // A profile that has started trading may leave something resting if the process is killed before it stops, so the
    // flag that lets startup skip the sweep has to go off before any order can be placed.
    [Test]
    public async Task StartBuying_MarksTheProfileAsTrading()
    {
        var state = StateMock();
        var profile = TestProfiles.NewProfile(tradesCleared: true);
        var handler = new StartBuyingHandler(Reader(state), state.Object, Purchases().Object, ReadyPreflight(), TestProfiles.Clearance(profile));

        await handler.HandleAsync();

        Assert.That(profile.TradesCleared, Is.False);
    }

    [Test]
    public async Task StartSelling_MarksTheProfileAsTrading()
    {
        var state = StateMock();
        var profile = TestProfiles.NewProfile(tradesCleared: true);
        var handler = new StartSellingHandler(Reader(state), state.Object, Purchases().Object, ReadyPreflight(), TestProfiles.Clearance(profile));

        await handler.HandleAsync();

        Assert.That(profile.TradesCleared, Is.False);
    }

    [Test]
    public void StartBuying_WhenPreflightFails_LeavesTheProfileCleared()
    {
        var state = StateMock();
        var profile = TestProfiles.NewProfile(tradesCleared: true);
        var handler = new StartBuyingHandler(Reader(state), state.Object, Purchases().Object, BlockedPreflight(), TestProfiles.Clearance(profile));

        Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync());
        Assert.That(profile.TradesCleared, Is.True);
    }

    [Test]
    public async Task StopBuying_StopsBuying()
    {
        var state = StateMock();
        var handler = new StopBuyingHandler(Reader(state), state.Object, Purchases().Object);

        await handler.HandleAsync();

        state.Verify(s => s.StopBuying(), Times.Once);
    }

    [Test]
    public async Task StopSelling_StopsSelling()
    {
        var state = StateMock();
        var handler = new StopSellingHandler(Reader(state), state.Object, Purchases().Object);

        await handler.HandleAsync();

        state.Verify(s => s.StopSelling(), Times.Once);
    }

    private static Mock<IBotState> StateMock()
    {
        var state = new Mock<IBotState>();
        state.SetupGet(s => s.Current).Returns(new BotStatus(false, false, null));
        return state;
    }

    private static TradeClearance Clearance() => TestProfiles.Clearance(TestProfiles.NewProfile(tradesCleared: false));

    private static Mock<IPurchaseLogStore> Purchases()
    {
        var purchases = new Mock<IPurchaseLogStore>();
        return purchases;
    }

    private static BotStatusReader Reader(Mock<IBotState> state)
    {
        var policy = new Mock<IBuyExecutionPolicy>();
        policy.SetupGet(p => p.DryRun).Returns(true);
        return new BotStatusReader(state.Object, Purchases().Object, policy.Object);
    }

    private static BotStartPreflight ReadyPreflight() => Preflight(dryRun: true);

    // A live start with no Steam session is refused.
    private static BotStartPreflight BlockedPreflight() => Preflight(dryRun: false);

    private static BotStartPreflight Preflight(bool dryRun)
    {
        var policy = new Mock<IBuyExecutionPolicy>();
        policy.SetupGet(p => p.DryRun).Returns(dryRun);
        return new BotStartPreflight(policy.Object, new Mock<ISteamTokenProvider>().Object, TestProfiles.FinishedStartup());
    }
}