using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Integration.Tests.Harness;
using System.Text.Json;
using WireMock.Matchers;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Operators;

// Steam's sell path, verified against the live market 2026-09-19 (the Steam Market probes): one copy listed at 10x its book, confirmed,
// read back and removed. What the capture corrected: sellitem answers 200 with requires_confirmation rather than 406, and
// it carries no listingid at all. The account reads moved to the new market's query actions when Steam retired
// /market/mylistings/ and /market/myhistory/ on 2026-12-03; their shapes follow the community clients that ported first.
public class SteamListingsTests : IntegrationTest
{
    private const ulong SteamId = 76561197960287930;

    private const string Hash = "AK-47 | Redline (Field-Tested)";

    private static readonly ItemRef Item = new(Hash, null, "730");

    private const string ListingId = "4707891234567890123";

    private const string AssetId = "53764867483";

    private async Task<IOperatorSelling> ReadyAsync()
    {
        await Host.EnableSteamMarketAsync();
        StubWallet();
        StubServerTime();
        return (IOperatorSelling)Host.CreateScope().ServiceProvider
            .GetRequiredService<IOperatorRegistry>().Get(OperatorId.Steam);
    }

    private void StubServerTime() =>
        Host.Wire
            .Given(Request.Create().WithPath("/ITwoFactorService/QueryTime/v1/").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { response = new { server_time = "1789207657" } })));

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

    // One query per category, told apart by the options object in qp.
    private void StubMyListings(object? listings = null, object? toConfirm = null, object? onHold = null)
    {
        StubListingCategory("active", listings);
        StubListingCategory("pendingconfirmation", toConfirm);
        StubListingCategory("onhold", onHold);
    }

    private void StubListingCategory(string category, object? rows)
    {
        var items = ((rows as IEnumerable<object>) ?? []).Select(listing => new { listing, description = new { market_hash_name = Hash } }).ToList();
        Host.Wire
            .Given(Request.Create().WithPath("/market/actions").WithParam("q", "QueryMyListings")
                .WithParam("qp", new WildcardMatcher($"*\"category\":\"{category}\"*")).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { data = new { eResult = 1, rgItems = items, cTotal = items.Count } })));
    }

    // event_type 3 is a sale and 4 a purchase. A sale states only the payout; time_event is in milliseconds.
    private void StubHistory(params object[] events) =>
        Host.Wire
            .Given(Request.Create().WithPath("/market/actions").WithParam("q", "QueryMyHistory").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { data = new { eResult = 1, rgItems = events, cTotal = events.Length } })));

    private static object HistoryEvent(int eventType) => new
    {
        event_type = eventType,
        time_event = 1789207657000,
        listing = new { listingid = "4707", asset = new { appid = 730, contextid = "2", id = AssetId } },
        description = new { market_hash_name = Hash },
        purchase = new { received_amount = "19500", paid_amount = "19500", paid_fee = "3000" },
    };

    private void StubSell(object body, int status = 200) =>
        Host.Wire
            .Given(Request.Create().WithPath("/market/sellitem/").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(status).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(body)));

    private void StubRemove(int status = 200) =>
        Host.Wire
            .Given(Request.Create().WithPath($"/market/removelisting/{ListingId}").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(status).WithHeader("Content-Type", "application/json")
                .WithBody("{}"));

    private void StubPendingConfirmation(string creatorId) =>
        Host.Wire
            .Given(Request.Create().WithPath("/mobileconf/getlist").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    success = true,
                    conf = new[]
                    {
                        new { id = "99887766", type = 12, creator_id = creatorId, nonce = "nonce-1", headline = "Community Market" },
                    },
                })));

    private void StubConfirmationOp() =>
        Host.Wire
            .Given(Request.Create().WithPath("/mobileconf/ajaxop").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { success = true })));

    // price and fee are the seller's payout and the buyer's fee, so 19500 + 3000 is the 225.00 gross the domain prices in.
    private static object ListingRow(long price = 19500, long fee = 3000, string? listingId = null) => new
    {
        listingid = listingId ?? ListingId,
        price,
        fee,
        status = 2,
        asset = new { appid = 730, contextid = "16", id = AssetId },
    };

    private IReadOnlyList<WireMock.Logging.ILogEntry> PostsTo(string path) =>
        Host.Wire.FindLogEntries(Request.Create().WithPath(path).UsingPost());

    private string FormOf(string path) => PostsTo(path)[^1].RequestMessage!.Body ?? string.Empty;

    [Test]
    public async Task GetListings_OnAnAccountWithNothingListed_ReportsNone()
    {
        var selling = await ReadyAsync();
        StubHistory();
        StubMyListings();

        var listings = await selling.GetListingsAsync([new ItemRef(Hash, null, "730")]);

        Assert.That(listings, Is.Empty);
    }

    // Measured 2026-09-19: /market/sellitem/ refuses a post that carries neither header, and one carrying only Origin
    // comes back 400 {"success":false,"message":"Session mismatch"} - which reads like a bad sessionid and is not. This is
    // the regression test for that, because the failure is silent until a real listing is attempted.
    [Test]
    public async Task List_SendsTheRefererAndOriginSteamDemandsOfAMarketFormPost()
    {
        var selling = await ReadyAsync();
        StubMyListings();
        StubSell(new { success = true });

        await selling.ListAsync([new SaleAdd(53764867483, 225m, "730")]);

        var headers = PostsTo("/market/sellitem/")[^1].RequestMessage!.Headers!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(headers["Referer"][0], Does.EndWith("/market/"));
            Assert.That(headers["Origin"][0], Is.Not.Empty);
        }
    }

    [Test]
    public async Task List_PostsTheSellersNetRatherThanTheGrossTheEngineDecided()
    {
        var selling = await ReadyAsync();
        StubMyListings();
        StubSell(new { success = true });

        await selling.ListAsync([new SaleAdd(53764867483, 225m, "730")]);

        var form = FormOf("/market/sellitem/");
        using (Assert.EnterMultipleScope())
        {
            // 225.00 to the buyer is 195.00 to us: the one write in this venue that converts.
            Assert.That(form, Does.Contain("price=19500"));
            Assert.That(form, Does.Contain("appid=730"));
            Assert.That(form, Does.Contain("contextid=2"));
            Assert.That(form, Does.Contain("assetid=53764867483"));
            Assert.That(form, Does.Contain("amount=1"));
        }
    }

    // NetFrom of an on-tick gross is routinely off-tick, because the fee is a staircase: 224.00 gross converts to 194.99.
    // Rounded up, not down - down would list under the floor the rule clamped the price to.
    [Test]
    public async Task List_RoundsTheNetUpToTheWalletIncrement()
    {
        var selling = await ReadyAsync();
        StubMyListings();
        StubSell(new { success = true });

        await selling.ListAsync([new SaleAdd(53764867483, 224m, "730")]);

        Assert.That(FormOf("/market/sellitem/"), Does.Contain("price=19500"));
    }

    [Test]
    public async Task List_WhenThePayoutWouldBeBelowSteamsMinimum_DoesNotList()
    {
        var selling = await ReadyAsync();
        StubMyListings();
        StubSell(new { success = true });

        await selling.ListAsync([new SaleAdd(53764867483, 0.5m, "730")]);

        Assert.That(PostsTo("/market/sellitem/"), Is.Empty);
    }

    // sellitem answers with no listing id at all, so the confirmation is found by the asset we just listed and then
    // matched on creator_id - which for a listing confirmation is the listing id, the same unforgeable match trades get.
    [Test]
    public async Task List_WhenSteamWantsAConfirmation_FindsTheListingAndConfirmsIt()
    {
        var selling = await ReadyAsync();
        StubMyListings(toConfirm: new[] { ListingRow() });
        StubSell(new { success = true, requires_confirmation = 1, needs_mobile_confirmation = true });
        StubPendingConfirmation(ListingId);
        StubConfirmationOp();

        await selling.ListAsync([new SaleAdd(53764867483, 225m, "730")]);

        Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/mobileconf/ajaxop").UsingGet()), Is.Not.Empty);
    }

    // Fail-closed, exactly as the buy path: a confirmation that does not carry our listing as its creator is left for the
    // user rather than approximated by headline or price.
    [Test]
    public async Task List_WhenNoConfirmationCarriesOurListing_ConfirmsNothing()
    {
        var selling = await ReadyAsync();
        StubMyListings(toConfirm: new[] { ListingRow() });
        StubSell(new { success = true, requires_confirmation = 1 });
        StubPendingConfirmation("some-other-creator");
        StubConfirmationOp();

        await selling.ListAsync([new SaleAdd(53764867483, 225m, "730")]);

        Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/mobileconf/ajaxop").UsingGet()), Is.Empty);
    }

    // An account on email confirmation cannot be automated at all, so this is a stop rather than a retry.
    [Test]
    public async Task List_OnAnEmailConfirmationAccount_RefusesWithSomethingTheUserCanAct()
    {
        var selling = await ReadyAsync();
        StubMyListings();
        StubSell(new { success = true, needs_email_confirmation = true, email_domain = "example.com" });

        await Assert.ThatAsync(
            async () => await selling.ListAsync([new SaleAdd(53764867483, 225m, "730")]),
            Throws.TypeOf<InvalidOperationException>().With.Message.Contains("mobile authenticator"));
    }

    [Test]
    public async Task GetListings_ReportsWhatIsOnSaleAsListedAtItsGross()
    {
        var selling = await ReadyAsync();
        StubMyListings(listings: new[] { ListingRow() });
        StubHistory();

        var listings = await selling.GetListingsAsync([Item]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(listings, Has.Count.EqualTo(1));
            Assert.That(listings[0].MarketHashName, Is.EqualTo(Hash));
            Assert.That(listings[0].Price, Is.EqualTo(225m));
            Assert.That(listings[0].Status, Is.EqualTo(1));
            Assert.That(listings[0].OperatorRef, Is.EqualTo("730"));
        }
    }

    // A held listing is still up. Leaving it out would have the sweep list the same copy a second time.
    [Test]
    public async Task GetListings_CountsAHeldListingAsListed()
    {
        var selling = await ReadyAsync();
        StubMyListings(onHold: new[] { ListingRow() });
        StubHistory();

        Assert.That(await selling.GetListingsAsync([Item]), Has.Count.EqualTo(1));
    }

    // Steam has no "my listings that sold" read: a sold listing simply leaves the listings, so history is the only place a
    // sale appears at all.
    [Test]
    public async Task GetListings_ReportsASaleFromHistoryRatherThanFromAListingStatus()
    {
        var selling = await ReadyAsync();
        StubMyListings();
        StubHistory(HistoryEvent(eventType: 3));

        var listings = await selling.GetListingsAsync([Item]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(listings, Has.Count.EqualTo(1));
            Assert.That(listings[0].Status, Is.EqualTo(2));
            Assert.That(listings[0].Price, Is.EqualTo(225m));
            Assert.That(listings[0].SoldAt, Is.EqualTo(DateTimeOffset.FromUnixTimeMilliseconds(1789207657000)));
        }
    }

    // Our own purchases share this feed and must not be read as sales.
    [Test]
    public async Task GetListings_DoesNotReportOurOwnPurchaseAsASale()
    {
        var selling = await ReadyAsync();
        StubMyListings();
        StubHistory(HistoryEvent(eventType: 4));

        Assert.That(await selling.GetListingsAsync([Item]), Is.Empty);
    }

    [Test]
    public async Task Remove_DelistsTheListingSteamHoldsForThatItem()
    {
        var selling = await ReadyAsync();
        StubMyListings(listings: new[] { ListingRow() });
        StubRemove();

        await selling.RemoveAsync(Item);

        Assert.That(PostsTo($"/market/removelisting/{ListingId}"), Is.Not.Empty);
    }

    [Test]
    public async Task RemoveAll_ReportsHowManyItActuallyRetired()
    {
        var selling = await ReadyAsync();
        StubMyListings(listings: new[] { ListingRow() });
        StubRemove();

        Assert.That(await selling.RemoveAllAsync([Item]), Is.EqualTo(1));
    }

    // Steam has no reprice primitive, so a move is a removal and a fresh listing - and the relist is a second write.
    [Test]
    public async Task Reprice_CancelsAndRelistsAtTheNewPrice()
    {
        var selling = await ReadyAsync();
        StubMyListings(listings: new[] { ListingRow() });
        StubRemove();
        StubSell(new { success = true });

        await selling.RepriceAsync(Item, 200m);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PostsTo($"/market/removelisting/{ListingId}"), Is.Not.Empty);
            Assert.That(FormOf("/market/sellitem/"), Does.Contain("price=17400"));
        }
    }

    // The cost of a reprice here is the mobile confirmation it raises, not the two requests - so a move smaller than the
    // threshold is refused rather than made, and the phone stays quiet.
    [Test]
    public async Task Reprice_ByLessThanTheHysteresis_LeavesTheListingAlone()
    {
        var selling = await ReadyAsync();
        StubMyListings(listings: new[] { ListingRow() });
        StubRemove();
        StubSell(new { success = true });

        await selling.RepriceAsync(Item, 223m);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PostsTo($"/market/removelisting/{ListingId}"), Is.Empty);
            Assert.That(PostsTo("/market/sellitem/"), Is.Empty);
        }
    }

    // The caller only asks for a reprice when it believes copies are listed, so an own-listings read with nothing in it
    // is that read failing, not a move with nothing left to do. Answering true would bank a price no listing holds.
    [Test]
    public async Task Reprice_WhenOurListingsCannotBeRead_IsARefusal()
    {
        var selling = await ReadyAsync();
        StubMyListings(listings: Array.Empty<object>());
        StubRemove();
        StubSell(new { success = true });

        Assert.That(await selling.RepriceAsync(Item, 200m), Is.False);
    }

    // A removal Steam refused means the copy sold or is already gone, and relisting it would be listing something we no
    // longer own.
    [Test]
    public async Task Reprice_WhenTheRemovalFails_DoesNotRelist()
    {
        var selling = await ReadyAsync();
        StubMyListings(listings: new[] { ListingRow() });
        StubRemove(status: 500);
        StubSell(new { success = true });

        await selling.RepriceAsync(Item, 200m);

        Assert.That(PostsTo("/market/sellitem/"), Is.Empty);
    }
}