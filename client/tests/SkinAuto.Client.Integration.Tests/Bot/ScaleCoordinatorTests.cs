using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Bot.GetPurchases;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Bot;

// The single-item tests prove a decision is right; these prove the pass still behaves once a real watchlist is loaded.
// Every defect they cover only appears in bulk: a per-item throw that took the venue down with it, a fill matched to the
// wrong row, an item priced in a currency the account does not hold, and a pass that quietly drops rows past some count.
public class ScaleCoordinatorTests : IntegrationTest
{
    // Dozens, not thousands: enough that an all-or-nothing pass and an off-by-one both show, small enough that the suite
    // stays quick. The rate limiter is real in these tests, so every extra item costs wall-clock time.
    private const int Items = 24;

    private static string Hash(int index) => $"Scale Item {index:D2} (Field-Tested)";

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

    private void StubSetOrder() =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/set-order").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody("""{"success":true}"""));

    private void StubOrdersLog(params object[] orders) =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/get-orders-log").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { success = true, orders })));

    private void StubMyListings(params object[] items) =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/items").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { success = true, items })));

    private void StubEmptyInventory() =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/my-inventory").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":true,"items":[]}"""));

    private Task<IReadOnlyList<PurchaseLogResponse>?> Purchases() =>
        Client.GetFromJsonAsync<IReadOnlyList<PurchaseLogResponse>>("/api/bot/purchases");

    private async Task ReadyForBiddingAsync()
    {
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.SetVerboseActivityAsync(true);
        Host.SetBotRunning(true);
    }

    [Test]
    public async Task AutoBid_DryRun_BidsForEveryItemOnTheList()
    {
        for (var i = 0; i < Items; i++)
        {
            await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash(i), basePrice: 10m + i, maxPrice: 40m + i);
        }

        await ReadyForBiddingAsync();
        await Client.PostAsJsonAsync("/api/bot/dry-run", new { Enabled = true });
        StubEmptyBook();

        await Host.RunAutoBidAsync();

        var bids = (await Purchases())!.Where(p => p.Status == PurchaseStatus.DryRunBid).ToList();
        using (Assert.EnterMultipleScope())
        {
            // Every row, not "at least one": a pass that bids for the first item and stops is the failure being chased.
            Assert.That(bids.Select(b => b.MarketHashName).Distinct().Count(), Is.EqualTo(Items));
            // Each at its own base price, so no row inherited a neighbour's number.
            Assert.That(bids.Select(b => b.Price).Distinct().Count(), Is.EqualTo(Items));
        }
    }

    // Scaled-up version of the single-item regression: with dozens on the list, one refusal must cost exactly one order.
    [Test]
    public async Task AutoBid_Live_WhenOneItemIsRefused_EveryOtherOrderIsStillPlaced()
    {
        for (var i = 0; i < Items; i++)
        {
            await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash(i), basePrice: 10m, maxPrice: 20m);
        }

        await ReadyForBiddingAsync();
        StubEmptyBook();
        StubNoActiveOrders();
        StubOrdersLog();

        // Narrow stub first by explicit priority - WireMock resolves by priority, not by registration order. One item's
        // set-order throws; a 500 rather than a success:false body, because only a throw exercises the isolation.
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/set-order").WithParam("market_hash_name", Hash(7)).UsingGet())
            .AtPriority(1)
            .RespondWith(Response.Create().WithStatusCode(500));
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/set-order").UsingGet())
            .AtPriority(5)
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":true}"""));

        await Host.RunAutoBidAsync();

        var placed = (await Purchases())!.Where(p => p.Status == PurchaseStatus.Bid).Select(p => p.MarketHashName).ToHashSet();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(placed, Does.Not.Contain(Hash(7)));
            Assert.That(placed, Has.Count.EqualTo(Items - 1));
        }
    }

    // Fills arrive as one batch for the whole venue. Matching them by item id is what stops a fill being credited to the
    // wrong row, which with one item on the list is unobservable because there is nothing else to credit it to.
    [Test]
    public async Task AutoBid_Live_CreditsEveryFillToItsOwnItem()
    {
        for (var i = 0; i < Items; i++)
        {
            await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash(i), basePrice: 10m, maxPrice: 20m);
        }

        await ReadyForBiddingAsync();
        StubEmptyBook();
        StubNoActiveOrders();
        StubSetOrder();
        StubOrdersLog([.. Enumerable.Range(0, Items).Select(i => new
        {
            hash_name = Hash(i),
            item_id = 5_000L + i,
            price = 1_000 + i,
            executed = "2099-01-01T00:00:00Z"
        })]);

        await Host.RunAutoBidAsync();

        var fills = (await Purchases())!.Where(p => p.Status == PurchaseStatus.Purchased).ToList();
        using (Assert.EnterMultipleScope())
        {
            // One row per item, and no hash recorded twice.
            Assert.That(fills.Select(f => f.MarketHashName).Distinct().Count(), Is.EqualTo(Items));
            // Each fill carried its own price. Deliberately not asserting the unit conversion - that belongs to the
            // single-item tests; what is being checked here is that a batch was not matched positionally, which would
            // give two rows the same number.
            Assert.That(fills.Select(f => f.Price).Distinct().Count(), Is.EqualTo(Items));
        }
    }

    // Re-running the same fill batch must not double-count. With dozens of rows a dedupe keyed on the wrong field still
    // looks right for the first item and wrong for the rest.
    [Test]
    public async Task AutoBid_Live_DoesNotRecordTheSameFillTwice()
    {
        for (var i = 0; i < Items; i++)
        {
            await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash(i), basePrice: 10m, maxPrice: 20m, quantity: 1);
        }

        await ReadyForBiddingAsync();
        StubEmptyBook();
        StubNoActiveOrders();
        StubSetOrder();
        StubOrdersLog([.. Enumerable.Range(0, Items).Select(i => new
        {
            hash_name = Hash(i),
            item_id = 6_000L + i,
            price = 1_200,
            executed = "2099-01-01T00:00:00Z"
        })]);

        await Host.RunAutoBidAsync();
        await Host.RunAutoBidAsync();

        var fills = (await Purchases())!.Count(p => p.Status == PurchaseStatus.Purchased);
        Assert.That(fills, Is.EqualTo(Items));
    }

    // An item priced in a currency the account does not hold must be skipped rather than bid on at face value. In bulk the
    // question is whether the filter is per item: a single mismatched row among dozens must not suppress the rest.
    [Test]
    public async Task AutoBid_DryRun_SkipsOnlyTheCurrencyMismatchedItems()
    {
        for (var i = 0; i < Items; i++)
        {
            await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash(i), basePrice: 10m, maxPrice: 20m);
        }

        await Host.AddBuyItemViaDbAsync(Game.Cs2, "Priced In Euro (Field-Tested)", basePrice: 10m, maxPrice: 20m, currency: Currency.Eur);
        await Host.ConfirmCurrencyAsync(Currency.Usd);
        await Host.SetMarketKeyAsync();
        await Host.SetVerboseActivityAsync(true);
        Host.SetBotRunning(true);
        await Client.PostAsJsonAsync("/api/bot/dry-run", new { Enabled = true });
        StubEmptyBook();

        await Host.RunAutoBidAsync();

        var bids = (await Purchases())!.Where(p => p.Status == PurchaseStatus.DryRunBid).Select(p => p.MarketHashName).ToHashSet();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(bids, Does.Not.Contain("Priced In Euro (Field-Tested)"));
            Assert.That(bids, Has.Count.EqualTo(Items));
        }
    }

    [Test]
    public async Task AutoSell_DryRun_ListsEveryItemOnTheList()
    {
        for (var i = 0; i < Items; i++)
        {
            await Host.AddSellItemViaDbAsync(Game.Cs2, Hash(i), basePrice: 50m + i, minPrice: 40m);
        }

        await ReadyForBiddingAsync();
        await Client.PostAsJsonAsync("/api/bot/dry-run", new { Enabled = true });
        StubEmptyBook();
        StubMyListings();
        StubEmptyInventory();

        await Host.RunAutoSellAsync();

        var listed = (await Purchases())!
            .Where(p => p.Status == PurchaseStatus.SaleListed)
            .Select(p => p.MarketHashName)
            .Distinct()
            .ToList();
        Assert.That(listed, Has.Count.EqualTo(Items));
    }

    // Not a benchmark - a stall detector. The pass is sequential per venue behind a real rate limiter, so dozens of items
    // must still finish in seconds; anything quadratic or anything that waits on a per-item timeout blows straight past this.
    [Test]
    public async Task AutoBid_DryRun_WithDozensOfItems_FinishesWithoutStalling()
    {
        for (var i = 0; i < Items; i++)
        {
            await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash(i), basePrice: 10m, maxPrice: 20m);
        }

        await ReadyForBiddingAsync();
        await Client.PostAsJsonAsync("/api/bot/dry-run", new { Enabled = true });
        StubEmptyBook();

        var started = Stopwatch.GetTimestamp();
        await Host.RunAutoBidAsync();
        var elapsed = Stopwatch.GetElapsedTime(started);

        await TestContext.Out.WriteLineAsync($"{Items} items in {elapsed.TotalSeconds:0.00}s");
        Assert.That(elapsed, Is.LessThan(TimeSpan.FromSeconds(60)));
    }
}