using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Selling.GetInventory;
using SkinAuto.Client.Shell.Features.Selling.GetSellMarket;
using System.Net.Http.Json;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Selling;

public class SellingQueryTests : IntegrationTest
{
    private const string Hash = "AWP | Asiimov (Field-Tested)";

    private void StubInventory(params object[] items) =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/my-inventory").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { success = true, items })));

    // One group per hash per sub-venue, and a held copy is kept rather than dropped: the user can set the rule up now and
    // the bot lists it once the lock clears, so hiding it only made the picker contradict the venue.
    [Test]
    public async Task GetInventory_GroupsByHashPerSubVenue_AndCountsHeldCopiesAsLocked()
    {
        await Host.SetMarketKeyAsync();
        StubInventory(
            new { id = "1", market_hash_name = Hash, tradable = 1 },
            new { id = "2", market_hash_name = Hash, tradable = 1 },
            new { id = "3", market_hash_name = "AK-47 | Redline (Field-Tested)", tradable = 0 });

        var groups = await Client.GetFromJsonAsync<IReadOnlyList<InventoryGroupResponse>>("/api/selling/inventory") ?? [];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(groups.Select(g => g.Group).Distinct(), Is.EquivalentTo(["CS2", "Dota 2", "Rust", "TF2"]));
            Assert.That(groups.Where(g => g.MarketHashName == Hash).Select(g => g.Count), Is.All.EqualTo(2));
            Assert.That(groups.Where(g => g.MarketHashName == Hash).Select(g => g.Locked), Is.All.Zero);
            Assert.That(groups.Where(g => g.MarketHashName != Hash).Select(g => g.Locked), Is.All.EqualTo(1));
        }
    }

    [Test]
    public async Task GetSellMarket_ReturnsLowestAskAndOwnedCount()
    {
        await Host.AddSellItemViaDbAsync(Game.Cs2, Hash, basePrice: 50m, minPrice: 40m);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();

        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/prices/class_instance/USD.json").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    [Hash] = new { market_hash_name = Hash, price = 55.0 },
                })));
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/items").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody("""{"success":true,"items":[]}"""));
        StubInventory(
            new { id = "1", market_hash_name = Hash, tradable = 1 },
            new { id = "2", market_hash_name = Hash, tradable = 1 },
            new { id = "3", market_hash_name = Hash, tradable = 1 });

        var quotes = await Client.GetFromJsonAsync<Dictionary<Guid, SellQuoteResponse>>("/api/selling/market");

        Assert.That(quotes!.Count, Is.EqualTo(1));
        var quote = quotes.Values.Single();
        Assert.That(quote.LowestAsk, Is.EqualTo(55m));
        Assert.That(quote.Owned, Is.EqualTo(3));
        Assert.That(quote.MyAsk, Is.Null);
    }

    [Test]
    public async Task GetSellMarket_ReturnsBothSidesOfTheLiveBook()
    {
        await Host.AddSellItemViaDbAsync(Game.Cs2, Hash, basePrice: 50m, minPrice: 40m);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/prices/class_instance/USD.json").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new Dictionary<string, object> { [Hash] = new { market_hash_name = Hash, price = 99.0 } })));
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/bid-ask").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody("""{"bid":[{"price":"42","total":"1"},{"price":"30","total":"2"}],"ask":[]}"""));
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/search-list-items-by-hash-name-all").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { success = true, data = new Dictionary<string, object[]> { [Hash] = [new { id = 1, price = "55000" }] } })));
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/items").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody("""{"success":true,"items":[]}"""));
        StubInventory(new { id = "1", market_hash_name = Hash, tradable = 1 });

        var quote = (await Client.GetFromJsonAsync<Dictionary<Guid, SellQuoteResponse>>("/api/selling/market"))!.Values.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(quote.LowestAsk, Is.EqualTo(55m));
            Assert.That(quote.BestBid, Is.EqualTo(42m));
        }
    }
}