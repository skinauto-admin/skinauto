using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Bot.GetPurchases;
using SkinAuto.Client.Shell.Features.Operators;
using System.Net.Http.Json;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Bot;

public class AutoSellCoordinatorTests : IntegrationTest
{
    private const string Hash = "AWP | Asiimov (Field-Tested)";

    private void StubEmptyBook()
    {
        StubEmptyOffers();
        StubEmptyBidAsk();
    }

    private void StubEmptyBidAsk() =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/bid-ask").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""{"bid":[],"ask":[]}"""));

    // The ask side of the book is the live offer list, not bid-ask. See TmClient.GetBookAsync.
    private void StubEmptyOffers() =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/search-item-by-hash-name", "/api/v2/search-list-items-by-hash-name-all").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody("""{"success":true,"data":[]}"""));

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

    [Test]
    public async Task DryRun_ListsAtBasePrice_WhenNoCompetition()
    {
        await Host.AddSellItemViaDbAsync(Game.Cs2, Hash, basePrice: 50m, minPrice: 40m);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.SetVerboseActivityAsync(true);
        await Client.PostAsJsonAsync("/api/bot/dry-run", new { Enabled = true });
        Host.SetBotRunning(true);
        StubEmptyBook();

        await Host.RunAutoSellAsync();

        var purchases = await Purchases();
        Assert.That(purchases!.Any(p => p.Status == PurchaseStatus.SaleListed && p.Price == 50m && p.MarketHashName == Hash), Is.True);
    }

    [Test]
    public async Task Live_DetectsSoldListing_LogsSold()
    {
        await Host.AddSellItemViaDbAsync(Game.Cs2, Hash, basePrice: 50m, minPrice: 40m);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        Host.SetBotRunning(true);
        StubMyListings(new { item_id = 999L, market_hash_name = Hash, price = 50m, status = "2", position = 0 });
        StubEmptyBook();
        StubEmptyInventory();
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/mass-set-price-mhn").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("""{"success":true}"""));

        await Host.RunAutoSellAsync();

        var purchases = await Purchases();
        Assert.That(purchases!.Any(p => p.Status == PurchaseStatus.Sold && p.Price == 50m && p.MarketHashName == Hash), Is.True);
    }

    // Status 7 is a sale already delivered and waiting out Steam's trade protection before the money settles - it stays in
    // /items for days. Read as sold, it was claimed by any new rule for the same item, which dropped to quantity 0 and
    // never listed: what the 2026-10-02 smoke run hit on a restored account.
    [Test]
    public async Task Live_SettledSale_IsNotRecordedAsANewSale()
    {
        await Host.AddSellItemViaDbAsync(Game.Cs2, Hash, basePrice: 50m, minPrice: 40m);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        Host.SetBotRunning(true);
        StubMyListings(new { item_id = 999L, market_hash_name = Hash, price = 50m, status = "7", position = 0 });
        StubEmptyBook();
        StubEmptyInventory();

        await Host.RunAutoSellAsync();

        var purchases = await Purchases();
        Assert.That(purchases!.Any(p => p.Status == PurchaseStatus.Sold), Is.False);
    }

    // A venue the bot cannot reach used to fail silently: the pass was caught, logged to a file nobody opens, and every
    // surface went on reading healthy. Now the venue says so, and verbose activity keeps a row.
    [Test]
    public async Task Live_VenueUnreachable_ReportsFailingAndLogsIt()
    {
        await Host.AddSellItemViaDbAsync(Game.Cs2, Hash, basePrice: 50m, minPrice: 40m);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.SetVerboseActivityAsync(true);
        Host.SetBotRunning(true);
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/items").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(500));

        // Two passes: one failure is deliberately tolerated, so the second is what makes the venue unreachable.
        await Host.RunAutoSellAsync();
        await Host.RunAutoSellAsync();

        var venues = await Client.GetFromJsonAsync<List<OperatorResponse>>("/api/operators");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(venues!.Single(v => v.Id == "tm").Activity, Is.EqualTo("failing"));
            Assert.That((await Purchases())!.Any(p => p.Status == PurchaseStatus.VenueFailing), Is.True);
        }
    }

    // The markets answer a 502 now and then and the next pass succeeds. Reporting that put "$0.00 Market unreachable"
    // in front of the user for a blip they could not act on, so a single failed pass must stay in the technical log.
    [Test]
    public async Task Live_OneFailedPass_IsNotReportedToTheUser()
    {
        await Host.AddSellItemViaDbAsync(Game.Cs2, Hash, basePrice: 50m, minPrice: 40m);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        Host.SetBotRunning(true);
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/items").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(502));

        await Host.RunAutoSellAsync();

        var venues = await Client.GetFromJsonAsync<List<OperatorResponse>>("/api/operators");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(venues!.Single(v => v.Id == "tm").Activity, Is.Not.EqualTo("failing"));
            Assert.That((await Purchases())!.Any(p => p.Status == PurchaseStatus.VenueFailing), Is.False);
        }
    }

    // The row carries no item, and ItemRef cannot exist without a hash name: building one anyway threw a domain error out
    // of the log's own GET, so one unreachable venue took the whole activity list down with it.
    [Test]
    public async Task Live_VenueUnreachable_LeavesTheActivityLogReadable()
    {
        await Host.AddSellItemViaDbAsync(Game.Cs2, Hash, basePrice: 50m, minPrice: 40m);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.SetVerboseActivityAsync(true);
        Host.SetBotRunning(true);
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/items").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(500));

        await Host.RunAutoSellAsync();

        var response = await Client.GetAsync("/api/bot/purchases", TestContext.CurrentContext.CancellationToken);
        Assert.That(response.StatusCode, Is.EqualTo(System.Net.HttpStatusCode.OK));
    }

    // One row per transition, not one per tick: a venue down for an hour is a line in the log, not three hundred.
    [Test]
    public async Task Live_VenueStillUnreachable_DoesNotLogItAgain()
    {
        await Host.AddSellItemViaDbAsync(Game.Cs2, Hash, basePrice: 50m, minPrice: 40m);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.SetVerboseActivityAsync(true);
        Host.SetBotRunning(true);
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/items").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(500));

        await Host.RunAutoSellAsync();
        await Host.RunAutoSellAsync();

        Assert.That((await Purchases())!.Count(p => p.Status == PurchaseStatus.VenueFailing), Is.EqualTo(1));
    }

    [Test]
    public async Task NotRunning_InDryRun_CancelsWithoutError()
    {
        await Host.AddSellItemViaDbAsync(Game.Cs2, Hash);
        await Host.ConfirmCurrencyAsync();
        await Client.PostAsJsonAsync("/api/bot/dry-run", new { Enabled = true });

        await Host.RunAutoSellAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Host.Wire.LogEntries, Is.Empty);
            Assert.That(await Purchases(), Is.Empty);
        }
    }

    // The scenario the live smoke could not pass: an owned, unlocked market.com copy has to actually reach the venue's
    // list call in one pass. It failed because the sell pass lists from an inventory cache that was empty on the pass it
    // was first read, so mass-add-to-sale was never called.
    [Test]
    public async Task Live_ListsAnOwnedUnlockedItem_CallsMassAddToSale()
    {
        await Host.AddSellItemViaDbAsync(Game.Cs2, Hash, basePrice: 50m, minPrice: 40m);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        Host.SetBotRunning(true);
        StubMyListings();
        StubEmptyBook();
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/update-inventory").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("""{"success":true}"""));
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/my-inventory").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { success = true, items = new[] { new { id = "555", market_hash_name = Hash, tradable = 1 } } })));
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/mass-add-to-sale").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":true,"items":[{"success":true,"asset":555,"item_id":777}]}"""));

        await Host.RunAutoSellAsync();

        Assert.That(
            Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/mass-add-to-sale").UsingPost()),
            Is.Not.Empty);
    }

    [Test]
    public async Task Live_OneOfThreeListedCopiesSells_RecordsOneSale_OnEveryPass_AndListsNoMore()
    {
        await LiveSellItemAsync(quantity: 3);
        StubMyListings(
            new { item_id = 1L, market_hash_name = Hash, price = 50m, status = "1", position = 0 },
            new { item_id = 2L, market_hash_name = Hash, price = 50m, status = "1", position = 0 },
            new { item_id = 3L, market_hash_name = Hash, price = 50m, status = "2", position = 0 });
        StubEmptyInventory();

        await Host.RunAutoSellAsync();
        await Host.RunAutoSellAsync();

        var purchases = await Purchases();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(purchases!.Count(p => p.Status == PurchaseStatus.Sold), Is.EqualTo(1));
            Assert.That(await SellQuantityAsync(), Is.EqualTo(2));
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/mass-add-to-sale").UsingPost()), Is.Empty);
        }
    }

    [Test]
    public async Task Live_InventoryCannotBeRead_StillRecordsTheSale_AndListsNothing()
    {
        await LiveSellItemAsync(quantity: 2);
        StubMyListings(new { item_id = 4L, market_hash_name = Hash, price = 50m, status = "2", position = 0 });
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/my-inventory", "/api/v2/update-inventory").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(500));

        await Host.RunAutoSellAsync();

        var purchases = await Purchases();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(purchases!.Count(p => p.Status == PurchaseStatus.Sold), Is.EqualTo(1));
            Assert.That(await SellQuantityAsync(), Is.EqualTo(1));
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/mass-add-to-sale").UsingPost()), Is.Empty);
        }
    }

    private async Task LiveSellItemAsync(int quantity)
    {
        await Host.AddSellItemViaDbAsync(Game.Cs2, Hash, basePrice: 50m, minPrice: 40m, quantity: quantity);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.SetVerboseActivityAsync(true);
        Host.SetBotRunning(true);
        StubEmptyBook();
    }

    private async Task<int> SellQuantityAsync()
    {
        using var scope = Host.CreateScope();
        var items = await scope.ServiceProvider.GetRequiredService<ISellItemStore>().ListAsync();
        return items.Single(i => i.MarketHashName == Hash).Quantity;
    }
}