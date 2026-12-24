using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using System.Diagnostics;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Platform;

public class RateLimitTests : IntegrationTest
{
    [Test]
    public async Task MarketCalls_AreThrottledToAtMostFourPerSecond()
    {
        await Host.SetMarketKeyAsync();
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/get-money").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":true,"money":10.0,"currency":"USD"}"""));

        using var scope = Host.CreateScope();
        var market = scope.ServiceProvider.GetRequiredService<ITmClient>();

        // 8 calls spaced >=250ms apart => at least 7 gaps => >=1750ms; assert a safe lower bound.
        var stopwatch = Stopwatch.StartNew();
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => market.GetBalanceAsync(Game.Cs2)));
        stopwatch.Stop();

        Assert.That(stopwatch.ElapsedMilliseconds, Is.GreaterThanOrEqualTo(1500));
    }
}