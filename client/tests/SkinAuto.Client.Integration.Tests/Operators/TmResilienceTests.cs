using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Operators;

public sealed class TmResilienceTests : IntegrationTest
{
    private static IRequestBuilder GetOrders => Request.Create().WithPath("/api/v2/get-orders").UsingGet();

    private static IRequestBuilder SetOrder => Request.Create().WithPath("/api/v2/set-order").UsingGet();

    private static IRequestBuilder BuyRequest => Request.Create().WithPath("/api/v2/buy").UsingGet();

    [SetUp]
    public async Task ReadyAsync()
    {
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
    }

    [Test]
    public async Task ARead_IsRetriedThroughTwoServerErrors()
    {
        Host.Wire.Given(GetOrders).InScenario("flaky").WillSetStateTo("one")
            .RespondWith(Response.Create().WithStatusCode(503));
        Host.Wire.Given(GetOrders).InScenario("flaky").WhenStateIs("one").WillSetStateTo("two")
            .RespondWith(Response.Create().WithStatusCode(503));
        Host.Wire.Given(GetOrders).InScenario("flaky").WhenStateIs("two")
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":true,"orders":[{"hash_name":"AK","price":1000}]}"""));

        var orders = await Market(m => m.GetActiveOrdersAsync(Game.Cs2));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(orders, Does.ContainKey("AK"));
            Assert.That(Host.Wire.FindLogEntries(GetOrders), Has.Count.EqualTo(3));
        }
    }

    [Test]
    public void ARead_RefusedWithAClientError_IsNotRetried()
    {
        Host.Wire.Given(GetOrders).RespondWith(Response.Create().WithStatusCode(400));

        Assert.That(async () => await Market(m => m.GetActiveOrdersAsync(Game.Cs2)), Throws.Exception);
        Assert.That(Host.Wire.FindLogEntries(GetOrders), Has.Count.EqualTo(1));
    }

    [Test]
    public void AnOrderWrite_IsNeverRetried_BecauseARetryCouldPlaceItTwice()
    {
        Host.Wire.Given(SetOrder).RespondWith(Response.Create().WithStatusCode(503));

        Assert.That(async () => await Market(async m =>
        {
            await m.SetOrderAsync(Game.Cs2, "AK", null, 10m, 1);
            return 0;
        }), Throws.Exception);
        Assert.That(Host.Wire.FindLogEntries(SetOrder), Has.Count.EqualTo(1));
    }

    [Test]
    public void ABuy_IsNeverRetried_BecauseARetryCouldBuyTwice()
    {
        Host.Wire.Given(BuyRequest).RespondWith(Response.Create().WithStatusCode(503));

        Assert.That(async () => await Market(m => m.BuyAsync(Game.Cs2, "AK", 10m, "ref")), Throws.Exception);
        Assert.That(Host.Wire.FindLogEntries(BuyRequest), Has.Count.EqualTo(1));
    }

    private async Task<T> Market<T>(Func<ITmClient, Task<T>> call)
    {
        using var scope = Host.CreateScope();
        return await call(scope.ServiceProvider.GetRequiredService<ITmClient>());
    }
}