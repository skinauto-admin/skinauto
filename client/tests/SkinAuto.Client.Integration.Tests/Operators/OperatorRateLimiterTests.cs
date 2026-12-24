using Microsoft.Extensions.Time.Testing;
using SkinAuto.Client.Infrastructure.Operators;
using SkinAuto.Client.Infrastructure.Operators.Steam;
using System.Net;

namespace SkinAuto.Client.Integration.Tests.Operators;

public class OperatorRateLimiterTests
{
    private static readonly Uri Book = new("https://steamcommunity.com/market/orderbook?q=Load");

    private static readonly Uri Inventory = new("https://steamcommunity.com/profiles/76561197960287930/inventory/");

    private FakeTimeProvider _time = null!;

    [SetUp]
    public void SetUp() => _time = new FakeTimeProvider(new DateTimeOffset(2026, 10, 3, 12, 0, 0, TimeSpan.Zero));

    private OperatorRateLimiters SteamLimiters(TimeSpan? interval = null) =>
        new(interval ?? TimeSpan.Zero, SteamMarketBudget.EndpointClass, _time);

    [Test]
    public void EndpointClass_SeparatesTheInventoryFromTheMarket()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(SteamMarketBudget.EndpointClass(Inventory), Is.Not.EqualTo(SteamMarketBudget.EndpointClass(Book)));
            Assert.That(
                SteamMarketBudget.EndpointClass(new Uri("https://steamcommunity.com/inventory/1/730/2")),
                Is.EqualTo(SteamMarketBudget.EndpointClass(Inventory)));
        }
    }

    [Test]
    public void For_TwoUrlsInTheSameClass_ShareOneLimiter()
    {
        var limiters = SteamLimiters();

        Assert.That(limiters.For(Book), Is.SameAs(limiters.For(new Uri("https://steamcommunity.com/market/orderbook?q=Load&qp=other"))));
    }

    // The listings read is ~186 KB a page against an order book of a few hundred bytes, so one of them cooling down must
    // not stall the other - the quote loop the engine prices on is the cheap one.
    [Test]
    public void EndpointClass_SeparatesTheListingsReadFromTheOrderBook()
    {
        Assert.That(
            SteamMarketBudget.EndpointClass(new Uri("https://steamcommunity.com/market/actions?q=QueryListingsForItem")),
            Is.Not.EqualTo(SteamMarketBudget.EndpointClass(Book)));
    }

    // A write holds its own budget too, and for the same reason: a throttled purchase must not hold up the quotes the
    // next decision is priced on.
    [Test]
    public void EndpointClass_SeparatesWritesFromReads()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                SteamMarketBudget.EndpointClass(new Uri("https://steamcommunity.com/market/createbuyorder/")),
                Is.Not.EqualTo(SteamMarketBudget.EndpointClass(Book)));
            Assert.That(
                SteamMarketBudget.EndpointClass(new Uri("https://steamcommunity.com/market/buylisting/123")),
                Is.EqualTo(SteamMarketBudget.EndpointClass(new Uri("https://steamcommunity.com/market/cancelbuyorder/"))));
        }
    }

    // A venue that classifies nothing gets exactly the single gate it had before endpoint classes existed.
    [Test]
    public void For_AVenueWithNoClassifier_IsOneLimiterForEverything()
    {
        var limiters = new OperatorRateLimiters(TimeSpan.Zero);

        Assert.That(limiters.For(Book), Is.SameAs(limiters.For(Inventory)));
    }

    [Test]
    public async Task WaitAsync_SpacesConsecutiveRequests_ToTheTick()
    {
        var limiter = new OperatorRateLimiter(TimeSpan.FromMilliseconds(200), _time);
        await limiter.WaitAsync(CancellationToken.None);

        var second = limiter.WaitAsync(CancellationToken.None);
        _time.Advance(TimeSpan.FromMilliseconds(199));
        var heldUntilTheSlot = !second.IsCompleted;
        _time.Advance(TimeSpan.FromMilliseconds(1));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(heldUntilTheSlot, Is.True);
            Assert.That(await Passes(second), Is.True);
        }
    }

    [Test]
    public async Task WaitAsync_AfterAQuietSpell_PassesAtOnce()
    {
        var limiter = new OperatorRateLimiter(TimeSpan.FromMilliseconds(200), _time);
        await limiter.WaitAsync(CancellationToken.None);
        _time.Advance(TimeSpan.FromSeconds(5));

        Assert.That(limiter.WaitAsync(CancellationToken.None).IsCompleted, Is.True);
    }

    [Test]
    public async Task BackOff_HoldsTheNextSlotUntilTheCooldownPasses()
    {
        var limiter = new OperatorRateLimiter(TimeSpan.Zero, _time);
        limiter.BackOff(TimeSpan.FromSeconds(30));

        Assert.That(await HeldFor(limiter, TimeSpan.FromSeconds(30)), Is.True);
    }

    // A shorter Retry-After arriving during a longer cooldown must not cut it short.
    [Test]
    public async Task BackOff_NeverShortensACooldownAlreadyRunning()
    {
        var limiter = new OperatorRateLimiter(TimeSpan.Zero, _time);
        limiter.BackOff(TimeSpan.FromSeconds(30));

        limiter.BackOff(TimeSpan.FromSeconds(5));

        Assert.That(await HeldFor(limiter, TimeSpan.FromSeconds(30)), Is.True);
    }

    [Test]
    public void WaitAsync_Cancelled_WhileHeld_Throws()
    {
        var limiter = new OperatorRateLimiter(TimeSpan.Zero, _time);
        limiter.BackOff(TimeSpan.FromSeconds(30));
        using var cancel = new CancellationTokenSource();

        var wait = limiter.WaitAsync(cancel.Token);
        cancel.Cancel();

        Assert.That(async () => await wait, Throws.InstanceOf<OperationCanceledException>());
    }

    // The whole reason budgets are per endpoint class: the Steam Market probes watched Steam's inventory page answer 429 while the order
    // book kept returning 200 in the same minute, so one endpoint's cooldown must not stall the rest of the venue.
    [Test]
    public void BackOff_OnOneClass_LeavesTheOtherFree()
    {
        var limiters = SteamLimiters();
        limiters.For(Inventory).BackOff(TimeSpan.FromMinutes(1));

        Assert.That(limiters.For(Book).WaitAsync(CancellationToken.None).IsCompleted, Is.True);
    }

    [Test]
    public async Task Handler_On429WithRetryAfterSeconds_BacksOffThatClassForThatLong()
    {
        var limiters = SteamLimiters();
        using var client = Client(limiters, Throttled(r => r.Headers.TryAddWithoutValidation("Retry-After", "45")));

        await client.GetAsync(Inventory);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(limiters.For(Book).WaitAsync(CancellationToken.None).IsCompleted, Is.True);
            Assert.That(await HeldFor(limiters.For(Inventory), TimeSpan.FromSeconds(45)), Is.True);
        }
    }

    [Test]
    public async Task Handler_On429WithRetryAfterDate_BacksOffUntilThatDate()
    {
        var limiters = SteamLimiters();
        var until = _time.GetUtcNow().AddSeconds(20);
        using var client = Client(limiters, Throttled(r => r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(until)));

        await client.GetAsync(Inventory);

        Assert.That(await HeldFor(limiters.For(Inventory), TimeSpan.FromSeconds(20)), Is.True);
    }

    // No Retry-After is the case worth pinning down: the venue said "too many" and nothing about when, so the limiter
    // has to pick a cooldown of its own rather than carry on at full speed.
    [Test]
    public async Task Handler_On429WithNoRetryAfter_BacksOffForAMinute()
    {
        var limiters = SteamLimiters();
        using var client = Client(limiters, Throttled(_ => { }));

        await client.GetAsync(Inventory);

        Assert.That(await HeldFor(limiters.For(Inventory), TimeSpan.FromSeconds(60)), Is.True);
    }

    [Test]
    public async Task Handler_OnASuccessfulResponse_DoesNotBackOff()
    {
        var limiters = SteamLimiters();
        using var client = Client(limiters, new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

        await client.GetAsync(Inventory);

        Assert.That(limiters.For(Inventory).WaitAsync(CancellationToken.None).IsCompleted, Is.True);
    }

    private static StubHandler Throttled(Action<HttpResponseMessage> decorate) => new(_ =>
    {
        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        decorate(response);
        return response;
    });

    private static HttpClient Client(OperatorRateLimiters limiters, StubHandler inner) =>
        new(new RateLimitingHandler(limiters) { InnerHandler = inner }) { BaseAddress = Book };

    // Held for exactly the cooldown: still waiting a tick before it ends, through the moment it does.
    private async Task<bool> HeldFor(OperatorRateLimiter limiter, TimeSpan cooldown)
    {
        var wait = limiter.WaitAsync(CancellationToken.None);
        _time.Advance(cooldown - TimeSpan.FromTicks(1));
        var held = !wait.IsCompleted;
        _time.Advance(TimeSpan.FromTicks(1));
        return held && await Passes(wait);
    }

    private static async Task<bool> Passes(Task wait) =>
        await Task.WhenAny(wait, Task.Delay(TimeSpan.FromSeconds(5))) == wait;

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}