using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Bot.GetPurchases;
using System.Net.Http.Json;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Bot;

public class AutoBidCoordinatorTests : IntegrationTest
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";

    private void StubEmptyBook()
    {
        StubEmptyOffers();
        StubEmptyBidAsk();
    }

    private void StubEmptyBidAsk() =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/bid-ask").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody("""{"bid":[],"ask":[]}"""));

    // The ask side of the book is the live offer list, not bid-ask. See TmClient.GetBookAsync.
    private void StubEmptyOffers() =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/search-item-by-hash-name", "/api/v2/search-list-items-by-hash-name-all").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody("""{"success":true,"data":[]}"""));

    private void StubNoActiveOrders() =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/get-orders").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody("""{"success":true,"orders":[]}"""));

    private void StubOrdersLog(params object[] orders) =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/get-orders-log").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { success = true, orders })));

    private void StubSetOrder() =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/set-order").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody("""{"success":true}"""));

    private Task<IReadOnlyList<PurchaseLogResponse>?> Purchases() =>
        Client.GetFromJsonAsync<IReadOnlyList<PurchaseLogResponse>>("/api/bot/purchases");

    [Test]
    public async Task DryRun_PlacesBidAtBasePrice_WhenNoCompetition()
    {
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash, basePrice: 10m, maxPrice: 20m);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.SetVerboseActivityAsync(true);
        await Client.PostAsJsonAsync("/api/bot/dry-run", new { Enabled = true });
        Host.SetBotRunning(true);
        StubEmptyBook();

        await Host.RunAutoBidAsync();

        var purchases = await Purchases();
        Assert.That(purchases!.Any(p => p.Status == PurchaseStatus.DryRunBid && p.Price == 10m && p.MarketHashName == Hash), Is.True);
    }

    // A single item the venue refuses used to abort the whole pass: Task.WhenAll surfaces the first exception and every
    // sibling's logs were dropped unflushed, so one bad row silently stopped this venue bidding at all, every cycle.
    [Test]
    public async Task Live_WhenOneItemFails_TheOthersStillGetTheirOrders()
    {
        const string Doomed = "AWP | Asiimov (Field-Tested)";
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Doomed, basePrice: 10m, maxPrice: 20m);
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash, basePrice: 10m, maxPrice: 20m);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.SetVerboseActivityAsync(true);
        Host.SetBotRunning(true);
        StubEmptyBook();
        StubNoActiveOrders();
        StubOrdersLog();
        // A 500, not a success:false body: only a throw exercises the isolation, and a refusal body is handled inline.
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/set-order").WithParam("market_hash_name", Doomed).UsingGet())
            .AtPriority(1)
            .RespondWith(Response.Create().WithStatusCode(500));
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/set-order").UsingGet())
            .AtPriority(5)
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":true}"""));

        await Host.RunAutoBidAsync();

        var purchases = await Purchases();
        Assert.That(purchases!.Any(p => p.MarketHashName == Hash && p.Status == PurchaseStatus.Bid), Is.True);
    }

    [Test]
    public async Task Live_PlacesOrder_WhenNoneResting()
    {
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash, basePrice: 10m, maxPrice: 20m);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.SetVerboseActivityAsync(true);
        Host.SetBotRunning(true);
        StubOrdersLog();
        StubNoActiveOrders();
        StubEmptyBook();
        StubSetOrder();

        await Host.RunAutoBidAsync();

        var purchases = await Purchases();
        Assert.That(purchases!.Any(p => p.Status == PurchaseStatus.Bid && p.Price == 10m && p.MarketHashName == Hash), Is.True);
        Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/set-order").UsingGet()), Is.Not.Empty);
    }

    [Test]
    public async Task Live_DetectsFill_LogsPurchasedAndDecrementsQuantity()
    {
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash, basePrice: 10m, maxPrice: 20m, quantity: 1);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        Host.SetBotRunning(true);
        StubOrdersLog(new { hash_name = Hash, item_id = 777L, price = 1000, executed = "2099-01-01T00:00:00Z" });
        StubNoActiveOrders();
        StubEmptyBook();
        StubSetOrder();

        await Host.RunAutoBidAsync();

        var purchases = await Purchases();
        Assert.That(purchases!.Any(p => p.Status == PurchaseStatus.Purchased && p.MarketHashName == Hash), Is.True);

        var item = await Host.GetBuyItemAsync(Hash);
        Assert.That(item!.Quantity, Is.EqualTo(0));
    }

    [Test]
    public async Task NotRunning_InDryRun_CancelsWithoutError()
    {
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash);
        await Host.ConfirmCurrencyAsync();
        await Client.PostAsJsonAsync("/api/bot/dry-run", new { Enabled = true });

        await Host.RunAutoBidAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Host.Wire.LogEntries, Is.Empty);
            Assert.That(await Purchases(), Is.Empty);
        }
    }

    [Test]
    public async Task Live_TheSameFillReportedOnTwoPasses_IsCountedOnce()
    {
        await LiveItemAsync(quantity: 2);
        StubOrdersLog(new { hash_name = Hash, item_id = 778L, price = 1000, executed = "2099-01-01T00:00:00Z" });

        await Host.RunAutoBidAsync();
        await Host.RunAutoBidAsync();

        var purchases = await Purchases();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(purchases!.Count(p => p.Status == PurchaseStatus.Purchased), Is.EqualTo(1));
            Assert.That((await Host.GetBuyItemAsync(Hash))!.Quantity, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task Live_FillCheckFails_PlacesNothing_AndRecordsTheFillOnceWhenItRecovers()
    {
        await LiveItemAsync(quantity: 2);
        var outage = Guid.NewGuid();
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/get-orders-log").UsingGet())
            .WithGuid(outage)
            .RespondWith(Response.Create().WithStatusCode(500));

        await Host.RunAutoBidAsync();
        var afterFailure = await Purchases();
        var ordersAfterFailure = Host.Wire.FindLogEntries(SetOrder).Count;
        Host.Wire.DeleteMapping(outage);
        StubOrdersLog(new { hash_name = Hash, item_id = 779L, price = 1000, executed = "2099-01-01T00:00:00Z" });
        await Host.RunAutoBidAsync();
        var afterRecovery = await Purchases();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterFailure!, Is.Empty);
            Assert.That(ordersAfterFailure, Is.Zero);
            Assert.That(afterRecovery!.Count(p => p.Status == PurchaseStatus.Purchased), Is.EqualTo(1));
            Assert.That((await Host.GetBuyItemAsync(Hash))!.Quantity, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task Live_AccountCurrencyChanges_CancelsTheRestingOrder_AndPlacesNoNewOne()
    {
        await LiveItemAsync(quantity: 1);
        StubOrdersLog();
        await Host.RunAutoBidAsync();
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/get-orders").UsingGet())
            .AtPriority(1)
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { success = true, orders = new[] { new { hash_name = Hash, price = 1000 } } })));
        await Host.ConfirmCurrencyAsync(Currency.Eur);
        Host.Wire.ResetLogEntries();

        await Host.RunAutoBidAsync();

        var orderCalls = Host.Wire.FindLogEntries(SetOrder).Select(e => e.RequestMessage!.Query!["price"].ToString()).ToList();
        Assert.That(orderCalls, Is.EqualTo(["0"]));
    }

    private static IRequestBuilder SetOrder => Request.Create().WithPath("/api/v2/set-order").UsingGet();

    private async Task LiveItemAsync(int quantity)
    {
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash, basePrice: 10m, maxPrice: 20m, quantity: quantity);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.SetVerboseActivityAsync(true);
        Host.SetBotRunning(true);
        StubNoActiveOrders();
        StubEmptyBook();
        StubSetOrder();
    }
}