using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Operators;

// Each game is its own host. Measured 2026-10-04: tf2.tm and rust.tm hung for 30 s at a time, and because the hosts were
// asked in turn and the first error ended the pass, a CS2 user's sales went undelivered while games they never trade timed out.
public class TmGameIsolationTests
{
    private static readonly PendingHandover Cs2Sale = new(new TradeOfferDraft(
        SteamAccount.FromEither(76561198000000002UL), "token", "secret", [new TradeOfferAsset(730, 2, 1L)]));

    private static async Task<(ClientAppHost Host, IServiceScope Scope)> StartAsync(Mock<ITmClient> market)
    {
        var host = await ClientAppHost.StartAsync(configureServices: services =>
        {
            services.RemoveAll<ITmClient>();
            services.AddScoped(_ => market.Object);
        });
        return (host, host.CreateScope());
    }

    private static Mock<ITmClient> MarketWhereTf2Hangs()
    {
        var market = new Mock<ITmClient>();
        market.Setup(m => m.GetPendingHandoversAsync(It.IsAny<Game>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        market.Setup(m => m.GetPendingHandoversAsync(Game.Cs2, It.IsAny<CancellationToken>())).ReturnsAsync([Cs2Sale]);
        market.Setup(m => m.GetPendingHandoversAsync(Game.Tf2, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TaskCanceledException("tf2.tm did not answer within 30 s"));
        market.Setup(m => m.GetExpectedTradesAsync(It.IsAny<Game>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        market.Setup(m => m.GetExpectedTradesAsync(Game.Rust, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("rust.tm 502"));
        return market;
    }

    private static T Venue<T>(IServiceScope scope) =>
        (T)scope.ServiceProvider.GetRequiredService<IOperatorRegistry>().Get(OperatorId.Tm);

    [Test]
    public async Task AGameHostThatHangs_DoesNotStopTheOthersHandovers()
    {
        var (host, scope) = await StartAsync(MarketWhereTf2Hangs());
        await using var _ = host;
        using var __ = scope;

        var pending = await Venue<IOperatorHandover>(scope).GetPendingHandoversAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pending, Has.Count.EqualTo(1));
            Assert.That(pending[0].OperatorRef, Is.EqualTo("Cs2"));
        }
    }

    [Test]
    public async Task AGameHostThatFails_DoesNotStopTheOthersExpectedTrades()
    {
        var market = MarketWhereTf2Hangs();
        market.Setup(m => m.GetExpectedTradesAsync(Game.Cs2, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ExpectedTrade("9403881823", "808054526", TradeDirection.In, OperatorId.Tm)]);
        var (host, scope) = await StartAsync(market);
        await using var _ = host;
        using var __ = scope;

        var trades = await Venue<IOperatorTrades>(scope).GetExpectedTradesAsync();

        Assert.That(trades.Single().TradeOfferId, Is.EqualTo("9403881823"));
    }
}