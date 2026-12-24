using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Integration.Tests.Harness;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Operators;

// Steam's buy-now path, against the shapes one authorised live purchase measured on 2026-09-13. The two that decide
// whether it is correct rather than merely working: the order book's ask is the buyer's gross, and the listings query is
// keyed on a bucket *group* that spans every wear - so the cheapest row in it is a different, cheaper item.
public class SteamSnipesTests : IntegrationTest
{
    private const ulong SteamId = 76561197960287930;

    private const string Hash = "Nova | Predator (Battle-Scarred)";

    private const string Group = "G182320AA013004";

    private const string ListingId = "522009341067580923";

    private static readonly ItemRef Item = new(Hash, null, "730");

    private async Task<IOperatorBuying> ReadyAsync()
    {
        await Host.EnableSteamMarketAsync();
        StubWallet();
        return (IOperatorBuying)Host.CreateScope().ServiceProvider
            .GetRequiredService<IOperatorRegistry>().Get(OperatorId.Steam);
    }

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

    // QueryDescription and QueryListingsForItem share one path, so the stubs are keyed on the action.
    private void StubDescription(bool commodity = false, string group = Group, string icon = "iconhash") =>
        Host.Wire
            .Given(Request.Create().WithPath("/market/actions").WithParam("q", "QueryDescription").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    data = new
                    {
                        market_hash_name = Hash,
                        market_bucket_group_id = group,
                        icon_url = icon,
                        commodity,
                        tags = new[]
                        {
                            new { category = "Weapon", internal_name = "weapon_nova" },
                            new { category = "Exterior", internal_name = "WearCategory4" },
                        },
                    },
                })));

    private void StubBook(long ask = 300) =>
        Host.Wire
            .Given(Request.Create().WithPath("/market/orderbook").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    data = new
                    {
                        success = true,
                        data = new { eCurrency = 18, rgCompactSellOrders = new[] { ask, 1 }, rgCompactBuyOrders = new[] { 200L, 4 } },
                    },
                })));

    private void StubListings(params object[] rows) =>
        Host.Wire
            .Given(Request.Create().WithPath("/market/actions").WithParam("q", "QueryListingsForItem").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { data = new { total_count = rows.Length, more = false, listings = rows } })));

    private static object Listing(string id = ListingId, long net = 100, long fee = 200, string? hash = null, bool mine = false) => new
    {
        listingid = id,
        unPricePerUnit = net,
        unFeePerUnit = fee,
        eCurrency = 18,
        bMine = mine,
        description = new { market_hash_name = hash ?? Hash },
    };

    private void StubBuy(int status = 200, object? body = null) =>
        Host.Wire
            .Given(Request.Create().WithPath($"/market/buylisting/{ListingId}").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(status).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(body ?? new { wallet_info = new { success = 1, wallet_balance = "24400" } })));

    private IReadOnlyList<WireMock.Logging.ILogEntry> ActionCalls(string action) =>
        Host.Wire.FindLogEntries(Request.Create().WithPath("/market/actions").WithParam("q", action).UsingGet());

    // Detection has to stay cheap: the listings read is ~186 KB, so a price check must not pay for it. No offer id is
    // the mechanism - the engine decides on the book price, and only the buy resolves a listing.
    [Test]
    public async Task GetCheapest_ReadsTheBookOnly_AndReportsGross()
    {
        var buying = await ReadyAsync();
        StubDescription();
        StubBook(ask: 300);

        var offer = await buying.GetCheapestAsync(Item);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offer!.Price, Is.EqualTo(3.00m));
            Assert.That(offer.OfferId, Is.Null);
            Assert.That(ActionCalls("QueryListingsForItem"), Is.Empty);
        }
    }

    // A case has no individually addressable listing, so there is nothing to snipe - and answering that from the cached
    // description costs nothing, where reading its book every tick would.
    [Test]
    public async Task GetCheapest_ForACommodity_IsNullAndNeverReadsTheBook()
    {
        var buying = await ReadyAsync();
        StubDescription(commodity: true);
        StubBook();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await buying.GetCheapestAsync(Item), Is.Null);
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/market/orderbook").UsingGet()), Is.Empty);
        }
    }

    // The facts are properties of the item, not of the market, so the second call must not ask again.
    [Test]
    public async Task GetCheapest_AsksForTheDescriptionOnce()
    {
        var buying = await ReadyAsync();
        StubDescription();
        StubBook();

        await buying.GetCheapestAsync(Item);
        await buying.GetCheapestAsync(Item);

        Assert.That(ActionCalls("QueryDescription"), Has.Count.EqualTo(1));
    }

    // The icon cache is otherwise fed only by inventory reads, so a watch-list item the user has never owned had no
    // thumbnail at all. QueryDescription carries one for any item (measured 2026-09-19), and it already runs for the group id.
    [Test]
    public async Task GetCheapest_LearnsTheIconForAnItemTheUserHasNeverOwned()
    {
        var buying = await ReadyAsync();
        StubDescription(icon: "learnedfromdescription");
        StubBook();
        using var scope = Host.CreateScope();
        var venue = scope.ServiceProvider.GetRequiredService<IOperatorRegistry>().Get(OperatorId.Steam);

        await buying.GetCheapestAsync(Item);

        Assert.That(venue.ImageUrl(Item, 64)?.AbsoluteUri, Does.Contain("learnedfromdescription"));
    }

    // The shape a live read returned on 2026-09-19: price_median is in MAJOR units of the wallet currency - the one price
    // on this venue that is not minor - and they are the GROSS a buyer paid. Before this the dialog left Base and Max empty
    // for Steam while filling them for market.csgo.
    [Test]
    public async Task GetHistory_ReadsSteamsMediansAsMajorUnitGrossPrices()
    {
        await ReadyAsync();
        Host.Wire
            .Given(Request.Create().WithPath("/market/actions").WithParam("q", "QueryPriceHistory").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    data = new
                    {
                        ecurrency = 18,
                        prices = new[]
                        {
                            new { time = 1789808400, price_median = 1.4562692642211914, purchases = 5 },
                            new { time = 1789812000, price_median = 2.0505282878875732, purchases = 3 },
                        },
                    },
                })));
        using var scope = Host.CreateScope();
        var quotes = (IOperatorQuotes)scope.ServiceProvider.GetRequiredService<IOperatorRegistry>().Get(OperatorId.Steam);

        var info = await quotes.GetHistoryAsync(Item);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(info!.Min, Is.EqualTo(1.46m));
            Assert.That(info.Max, Is.EqualTo(2.05m));
            Assert.That(info.History, Has.Count.EqualTo(2));
            Assert.That(info.History[0].At, Is.EqualTo(DateTimeOffset.FromUnixTimeSeconds(1789808400)));
        }
    }

    [Test]
    public async Task Buy_SendsTheNetAndFeeSplitAndTheirSum()
    {
        var buying = await ReadyAsync();
        StubDescription();
        StubListings(Listing(net: 100, fee: 200));
        StubBuy();

        var result = await buying.BuyAsync(Item, 3.00m, "ref-1");

        var form = Host.Wire.FindLogEntries(Request.Create().WithPath($"/market/buylisting/{ListingId}").UsingPost())[0]
            .RequestMessage!.Body ?? string.Empty;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.Id, Is.EqualTo(ListingId));
            Assert.That(form, Does.Contain("subtotal=100"));
            Assert.That(form, Does.Contain("fee=200"));
            Assert.That(form, Does.Contain("total=300"));
            Assert.That(form, Does.Contain("tradefee_tax=0"));
        }
    }

    // The group spans every wear of a skin, cheapest first, so an unfiltered page 0 is a cheaper variant of the same
    // name. Both halves matter: the filters narrow the search, the name check is what makes the answer right.
    [Test]
    public async Task Buy_SendsTheGroupAndItsTagFilters()
    {
        var buying = await ReadyAsync();
        StubDescription();
        StubListings(Listing());
        StubBuy();

        await buying.BuyAsync(Item, 3.00m, "ref-1");

        var query = ActionCalls("QueryListingsForItem")[0].RequestMessage!.Query!["qp"][0];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(query, Does.Contain(Group));
            Assert.That(query, Does.Contain("WearCategory4"));
            Assert.That(query, Does.Contain("weapon_nova"));
        }
    }

    [Test]
    public async Task Buy_RefusesAListingOfADifferentItemInTheSameGroup()
    {
        var buying = await ReadyAsync();
        StubDescription();
        StubListings(Listing(hash: "Nova | Predator (Well-Worn)"));
        StubBuy();

        var result = await buying.BuyAsync(Item, 3.00m, "ref-1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Success, Is.False);
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath($"/market/buylisting/{ListingId}").UsingPost()), Is.Empty);
        }
    }

    // The ladder moves between the price check and the buy, and paying more than was decided is the one outcome worth
    // refusing outright rather than logging afterwards.
    [Test]
    public async Task Buy_RefusesWhenTheCheapestCopyMovedAboveTheCap()
    {
        var buying = await ReadyAsync();
        StubDescription();
        StubListings(Listing(net: 400, fee: 100));
        StubBuy();

        var result = await buying.BuyAsync(Item, 3.00m, "ref-1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Success, Is.False);
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath($"/market/buylisting/{ListingId}").UsingPost()), Is.Empty);
        }
    }

    // Expected when polling, not an incident: something else took it while we were deciding.
    // Live shape of 2026-12-24 once Steam throttles: eResult 10 and no rows. Read as "nobody selling" it hid every throttled
    // snipe; thrown, the coordinator would count it as a purchase in flight that Steam then reports delivered.
    [Test]
    public async Task Buy_WhenSteamRefusesTheListingsRead_FailsWithoutThrowingOrBuying()
    {
        var buying = await ReadyAsync();
        StubDescription();
        StubBuy();
        Host.Wire
            .Given(Request.Create().WithPath("/market/actions").WithParam("q", "QueryListingsForItem").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody("""{"data":{"eResult":10,"listings":[]}}"""));

        var result = await buying.BuyAsync(Item, 3.00m, "ref-1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Error, Does.Contain("busy"));
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath($"/market/buylisting/{ListingId}").UsingPost()), Is.Empty);
        }
    }

    [Test]
    public async Task Buy_WhenNothingIsListedAnyMore_FailsWithoutThrowing()
    {
        var buying = await ReadyAsync();
        StubDescription();
        StubListings();

        Assert.That((await buying.BuyAsync(Item, 3.00m, "ref-1")).Success, Is.False);
    }

    [Test]
    public async Task Buy_RefusesOurOwnListing()
    {
        var buying = await ReadyAsync();
        StubDescription();
        StubListings(Listing(mine: true));
        StubBuy();

        Assert.That((await buying.BuyAsync(Item, 3.00m, "ref-1")).Success, Is.False);
    }

    // Steam answered a real purchase with success buried inside wallet_info rather than at the top level, so the status
    // is what decides - and a 200 with no wallet at all is not a purchase.
    [Test]
    public async Task Buy_TreatsABodyWithNoWalletAsAFailure()
    {
        var buying = await ReadyAsync();
        StubDescription();
        StubListings(Listing());
        StubBuy(body: new { message = "There was a problem completing your purchase." });

        var result = await buying.BuyAsync(Item, 3.00m, "ref-1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Error, Does.Contain("problem completing"));
        }
    }

    // A purchase needed no confirmation when measured, but a 406 is how Steam asks for one on the buy-order path, so the
    // same loop is here - and fails closed on an id that is not actually pending.
    [Test]
    public async Task Buy_ConfirmsAndRetries_WhenSteamAnswers406NeedingConfirmation()
    {
        var buying = await ReadyAsync();
        StubDescription();
        StubListings(Listing());
        StubServerTime();
        StubPendingConfirmation("99887766");
        StubConfirmationOp();
        Host.Wire
            .Given(Request.Create().WithPath($"/market/buylisting/{ListingId}").UsingPost())
            .InScenario("confirm")
            .WillSetStateTo("confirmed")
            .RespondWith(Response.Create().WithStatusCode(406).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { need_confirmation = true, confirmation = new { confirmation_id = "99887766" } })));
        Host.Wire
            .Given(Request.Create().WithPath($"/market/buylisting/{ListingId}").UsingPost())
            .InScenario("confirm")
            .WhenStateIs("confirmed")
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { wallet_info = new { success = 1 } })));

        var result = await buying.BuyAsync(Item, 3.00m, "ref-1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Success, Is.True);
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/mobileconf/ajaxop").UsingGet()), Is.Not.Empty);
        }
    }

    [Test]
    public async Task Buy_WhenTheQuotedConfirmationIsNotPending_FailsClosed()
    {
        var buying = await ReadyAsync();
        StubDescription();
        StubListings(Listing());
        StubServerTime();
        StubNoPendingConfirmations();
        StubBuy(status: 406, body: new { need_confirmation = true, confirmation = new { confirmation_id = "99887766" } });

        Assert.That((await buying.BuyAsync(Item, 3.00m, "ref-1")).Success, Is.False);
    }

    // A Steam purchase is complete when buylisting returns, so nothing is left for the reconciler to chase for a day.
    [Test]
    public async Task GetPurchase_ReportsATerminalStage()
    {
        var buying = await ReadyAsync();

        Assert.That((await buying.GetPurchaseAsync(Item, "ref-1"))!.Stage, Is.EqualTo("delivered"));
    }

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
                    conf = new[] { new { id, type = 12, creator_id = ListingId, nonce = "n", headline = "Community Market" } },
                })));

    private void StubConfirmationOp() =>
        Host.Wire
            .Given(Request.Create().WithPath("/mobileconf/ajaxop").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { success = true })));

    private void StubNoPendingConfirmations() =>
        Host.Wire
            .Given(Request.Create().WithPath("/mobileconf/getlist").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { success = true, conf = Array.Empty<object>() })));
}