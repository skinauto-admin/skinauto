using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Integration.Tests.Harness;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Operators;

// Steam's buy-order write path, against the shapes one authorised live cycle measured on 2026-09-13. The two that would
// otherwise have been guessed wrong: need_confirmation arrives as HTTP 406, and buy_orders quotes its numbers as strings.
public class SteamBuyOrdersTests : IntegrationTest
{
    private const ulong SteamId = 76561197960287930;

    private const string Hash = "Chroma 3 Case";

    private static readonly ItemRef Item = new(Hash, null, "730");

    private const string OrderId = "8661806597";

    private const string ConfirmationId = "15192458207395494130";

    private async Task<IOperatorBidding> ReadyAsync()
    {
        await Host.EnableSteamMarketAsync();
        StubWallet();
        StubServerTime();
        return (IOperatorBidding)Host.CreateScope().ServiceProvider
            .GetRequiredService<IOperatorRegistry>().Get(OperatorId.Steam);
    }

    // mobileconf signs its requests with Steam's own clock.
    private void StubServerTime() =>
        Host.Wire
            .Given(Request.Create().WithPath("/ITwoFactorService/QueryTime/v1/").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { response = new { server_time = "1789207657" } })));

    private void StubPendingConfirmation(string id) =>
        Host.Wire
            .Given(Request.Create().WithPath("/mobileconf/getlist").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    success = true,
                    conf = new[] { new { id, type = 12, creator_id = OrderId, nonce = "nonce-1", headline = "Community Market" } },
                })));

    private void StubConfirmationOp(bool success = true) =>
        Host.Wire
            .Given(Request.Create().WithPath("/mobileconf/ajaxop").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { success })));

    private void StubNoPendingConfirmations() =>
        Host.Wire
            .Given(Request.Create().WithPath("/mobileconf/getlist").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { success = true, conf = Array.Empty<object>() })));

    private void StubWallet() =>
        Host.Wire
            .Given(Request.Create().WithPath($"/profiles/{SteamId}/inventory/").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "text/html")
                .WithBody($"<html><script>g_rgWalletInfo = {JsonSerializer.Serialize(new
                {
                    wallet_currency = 18,
                    wallet_fee_minimum = "100",
                    wallet_fee_percent = "0.05",
                    wallet_publisher_fee_percent_default = "0.10",
                    wallet_balance = "24700",
                    wallet_currency_increment = "100",
                    wallet_market_minimum = "100",
                })};</script></html>"));

    private void StubCreate(object body, int status = 200) =>
        Host.Wire
            .Given(Request.Create().WithPath("/market/createbuyorder/").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(status).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(body)));

    private void StubBuyOrders(params object[] orders) =>
        Host.Wire
            .Given(Request.Create().WithPath("/market/actions").WithParam("q", "QueryMyBuyOrders").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    data = new { eResult = 1, rgItems = orders.Select(order => new { order }), cTotal = orders.Length },
                })));

    private void StubCancel(int success = 1) =>
        Host.Wire
            .Given(Request.Create().WithPath("/market/cancelbuyorder/").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { success })));

    private void StubHistory(object body) =>
        Host.Wire
            .Given(Request.Create().WithPath("/market/actions").WithParam("q", "QueryMyHistory").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(body)));

    // hash_name is the plain market hash name rather than the opaque bucket id Steam's own dialog posts. Numbers arrive as
    // strings on some fields and numbers on others, so the row mixes both.
    private static object BuyOrderRow(string price = "300", int appId = 730, string? hash = null) => new
    {
        appid = appId,
        hash_name = hash ?? Hash,
        wallet_currency = 18,
        price,
        quantity = 1,
        quantity_remaining = "1",
        buy_orderid = OrderId,
    };

    private IReadOnlyList<WireMock.Logging.ILogEntry> PostsTo(string path) =>
        Host.Wire.FindLogEntries(Request.Create().WithPath(path).UsingPost());

    private string FormOf(string path) => PostsTo(path)[^1].RequestMessage!.Body ?? string.Empty;

    [Test]
    public async Task PlaceOrder_PostsTheHashNameAndTheWholeOrderAsPriceTotal()
    {
        var bidding = await ReadyAsync();
        StubCreate(new { success = 1, buy_orderid = OrderId });
        StubBuyOrders();

        await bidding.PlaceOrderAsync(Item, 3m, 4);

        var form = FormOf("/market/createbuyorder/");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(form, Does.Contain("market_hash_name=Chroma+3+Case"));
            // price_total is the whole order, so four at 3.00 is 1200 minor units rather than 300.
            Assert.That(form, Does.Contain("price_total=1200"));
            Assert.That(form, Does.Contain("quantity=4"));
            Assert.That(form, Does.Contain("currency=18"));
            Assert.That(form, Does.Contain("tradefee_tax=0"));
        }
    }

    // Steam cross-checks the sessionid form field against the sessionid cookie, so a write built from two different
    // credentials fails CSRF. S1 minted a fresh sessionid per read, which was harmless until there was a write.
    [Test]
    public async Task PlaceOrder_SendsTheSameSessionIdInTheFormAndTheCookie()
    {
        var bidding = await ReadyAsync();
        StubCreate(new { success = 1, buy_orderid = OrderId });
        StubBuyOrders();

        await bidding.PlaceOrderAsync(Item, 3m, 1);

        var request = PostsTo("/market/createbuyorder/")[^1].RequestMessage!;
        var cookie = request.Headers!["Cookie"][0];
        var sessionId = (request.Body ?? string.Empty)
            .Split('&').First(p => p.StartsWith("sessionid=", StringComparison.Ordinal))["sessionid=".Length..];

        Assert.That(cookie, Does.Contain($"sessionid={sessionId}"));
    }

    // The wallet increment is the tick, and on a whole-unit currency a fractional bid is simply refused. Rounded down,
    // because rounding a bid up would pay more than the engine decided to.
    [Test]
    public async Task PlaceOrder_RoundsDownToTheWalletsTick()
    {
        var bidding = await ReadyAsync();
        StubCreate(new { success = 1, buy_orderid = OrderId });
        StubBuyOrders();

        await bidding.PlaceOrderAsync(Item, 224.50m, 1);

        Assert.That(FormOf("/market/createbuyorder/"), Does.Contain("price_total=22400"));
    }

    // The finding that would have shipped as a bug: Steam answers need_confirmation with 406, which Refit turns into a
    // throw. The confirmation id is in that body, so the whole flow depends on reading it off a failed status.
    [Test]
    public async Task PlaceOrder_ConfirmsAndRetries_WhenSteamAnswers406NeedingConfirmation()
    {
        var bidding = await ReadyAsync();
        StubPendingConfirmation(ConfirmationId);
        StubConfirmationOp();
        Host.Wire
            .Given(Request.Create().WithPath("/market/createbuyorder/").UsingPost())
            .InScenario("confirm")
            .WillSetStateTo("confirmed")
            .RespondWith(Response.Create().WithStatusCode(406).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    need_confirmation = true,
                    confirmation = new { confirmation_id = ConfirmationId },
                    success = 22,
                })));
        Host.Wire
            .Given(Request.Create().WithPath("/market/createbuyorder/").UsingPost())
            .InScenario("confirm")
            .WhenStateIs("confirmed")
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { success = 1, buy_orderid = OrderId })));
        StubBuyOrders();

        await bidding.PlaceOrderAsync(Item, 3m, 1);

        var posts = PostsTo("/market/createbuyorder/");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/mobileconf/ajaxop").UsingGet()), Is.Not.Empty);
            Assert.That(posts, Has.Count.EqualTo(2));
            Assert.That(posts[0].RequestMessage!.Body, Does.Contain("confirmation=0"));
            Assert.That(posts[1].RequestMessage!.Body, Does.Contain($"confirmation={ConfirmationId}"));
        }
    }

    // Fail closed: an id Steam quoted but will not list is left for the user rather than approximated against a headline.
    [Test]
    public async Task PlaceOrder_Throws_WhenTheQuotedConfirmationIsNotPending()
    {
        var bidding = await ReadyAsync();
        StubNoPendingConfirmations();
        StubCreate(new { need_confirmation = true, confirmation = new { confirmation_id = ConfirmationId }, success = 22 }, status: 406);

        await Assert.ThatAsync(
            async () => await bidding.PlaceOrderAsync(Item, 3m, 1),
            Throws.InstanceOf<InvalidOperationException>());
    }

    [Test]
    public async Task GetActiveOrders_ReadsThePriceOffAStringAndNamesTheItem()
    {
        var bidding = await ReadyAsync();
        StubBuyOrders(BuyOrderRow());

        var orders = await bidding.GetActiveOrdersAsync([Item]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(orders, Has.Count.EqualTo(1));
            Assert.That(orders[0].Price, Is.EqualTo(3.00m));
            Assert.That(orders[0].Item.MarketHashName, Is.EqualTo(Hash));
            Assert.That(orders[0].Item.OperatorRef, Is.EqualTo("730"));
        }
    }

    // mylistings is account-wide, so an order for something the engine is not tracking has to be filtered out rather
    // than reported as ours to manage.
    [Test]
    public async Task GetActiveOrders_IgnoresAnOrderForSomethingNotInPlay()
    {
        var bidding = await ReadyAsync();
        StubBuyOrders(BuyOrderRow(hash: "Some Other Case"));

        Assert.That(await bidding.GetActiveOrdersAsync([Item]), Is.Empty);
    }

    [Test]
    public async Task CancelOrder_ResolvesTheOrderIdFromMyListings()
    {
        var bidding = await ReadyAsync();
        StubBuyOrders(BuyOrderRow());
        StubCancel();

        await bidding.CancelOrderAsync(Item);

        Assert.That(FormOf("/market/cancelbuyorder/"), Does.Contain($"buy_orderid={OrderId}"));
    }

    [Test]
    public async Task CancelAllOrders_CountsOnlyWhatSteamAccepted()
    {
        var bidding = await ReadyAsync();
        StubBuyOrders(BuyOrderRow());
        StubCancel(success: 0);

        Assert.That(await bidding.CancelAllOrdersAsync([Item]), Is.Zero);
    }

    // A fill costs the buyer the payout plus the fee, and the domain prices in gross, so both halves are added.
    [Test]
    public async Task GetFills_ReportsOurOwnPurchaseAtItsGrossPrice()
    {
        var bidding = await ReadyAsync();
        StubHistory(History());

        var fills = await bidding.GetFillsAsync([Item]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fills, Has.Count.EqualTo(1));
            Assert.That(fills[0].MarketHashName, Is.EqualTo(Hash));
            Assert.That(fills[0].Price, Is.EqualTo(3.00m));
            // new_id, not id: that is where the copy landed in our inventory, and what a later sale addresses.
            Assert.That(fills[0].ItemId, Is.EqualTo(53747638695));
            Assert.That(fills[0].ExecutedAt, Is.EqualTo(DateTimeOffset.FromUnixTimeMilliseconds(1789207657000)));
        }
    }

    // Steam's history is account-wide and lists our sales next to our purchases, so a sale must not be recorded as a buy
    // order filling.
    [Test]
    public async Task GetFills_IgnoresASaleToSomebodyElse()
    {
        var bidding = await ReadyAsync();
        StubHistory(History(eventType: 3));

        Assert.That(await bidding.GetFillsAsync([Item]), Is.Empty);
    }

    [Test]
    public async Task GetFills_IgnoresAListingThatWasOnlyCancelled()
    {
        var bidding = await ReadyAsync();
        StubHistory(History(eventType: 2));

        Assert.That(await bidding.GetFillsAsync([Item]), Is.Empty);
    }

    // event_type 4 is a purchase, 3 a sale, 1 and 2 a listing created or cancelled. time_event is in milliseconds.
    private static object History(int eventType = 4) => new
    {
        data = new
        {
            eResult = 1,
            cTotal = 1,
            rgItems = new[]
            {
                new
                {
                    event_type = eventType,
                    time_event = 1789207657000,
                    listing = new
                    {
                        listingid = "572674836861626199",
                        asset = new { appid = 730, contextid = "16", id = "48242670700", new_id = "53747638695" },
                    },
                    description = new { market_hash_name = Hash },
                    purchase = new { paid_amount = "100", paid_fee = "200", received_amount = "100" },
                },
            },
        },
    };
}