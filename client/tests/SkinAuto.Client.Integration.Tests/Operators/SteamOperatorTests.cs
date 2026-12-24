using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Steam;
using SkinAuto.Client.Integration.Tests.Harness;
using System.Globalization;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace SkinAuto.Client.Integration.Tests.Operators;

public class SteamOperatorTests : IntegrationTest
{
    private const ulong SteamId = 76561197960287930;

    private const string Hash = "AK-47 | Redline (Field-Tested)";

    private static readonly ItemRef Cs2Item = new(Hash, null, "730");

    private const string Bounce = "eligibility-bounce";

    // Serialised rather than hand-written: the wallet is JSON inlined in HTML, and escaping braces by hand in a raw
    // string literal is how the fee percentages end up subtly wrong in a fixture.
    private void StubWallet(int currency = 18, long balance = 24700) =>
        Host.Wire
            .Given(Request.Create().WithPath($"/profiles/{SteamId}/inventory/").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "text/html")
                .WithBody(WalletPage(currency, balance)));

    private static string WalletPage(int currency = 18, long balance = 24700) =>
        $"<html><script>g_rgWalletInfo = {JsonSerializer.Serialize(new
        {
            wallet_currency = currency,
            wallet_country = "UA",
            wallet_fee = "1",
            wallet_fee_minimum = "100",
            wallet_fee_percent = "0.05",
            wallet_publisher_fee_percent_default = "0.10",
            wallet_fee_base = "0",
            wallet_balance = balance.ToString(),
            wallet_currency_increment = "100",
            wallet_market_minimum = "100",
        })};</script></html>";

    // The gate as Steam actually answers it: a short-lived webTradeEligibility cookie and a redirect back to the target.
    // granting: false is the gate refusing, which must leave the request bounced rather than retried forever.
    private void StubEligibilityGate(bool granting = true, string verdict = @"{""allowed"":1}")
    {
        var response = Response.Create().WithStatusCode(302).WithHeader("Location", $"/profiles/{SteamId}/inventory/");
        Host.Wire
            .Given(Request.Create().WithPath("/market/eligibilitycheck/").UsingGet())
            .RespondWith(granting
                ? response.WithHeader(
                    "Set-Cookie", $"webTradeEligibility={Uri.EscapeDataString(verdict)}; Max-Age=30; path=/; HttpOnly")
                : response);
    }

    // Scenario states rather than matching on the granted cookie: WireMock scores a partial header match, so a stub keyed
    // on that cookie answers the first request too - which let this test pass without the gate ever being involved. The
    // opening state of a scenario is unnamed, so the first stub sets a state and does not ask for one.
    private void StubInventoryBounceThen(string next) =>
        BounceResponse(Host.Wire
            .Given(Request.Create().WithPath($"/profiles/{SteamId}/inventory/").UsingGet())
            .InScenario(Bounce)
            .WillSetStateTo(next));

    private void StubInventoryAlwaysBounces() =>
        BounceResponse(Host.Wire.Given(Request.Create().WithPath($"/profiles/{SteamId}/inventory/").UsingGet()));

    // Absolute, like Steam's own, and on this host - a redirect naming another host must not be followed with the session
    // attached, which one of the tests below pins.
    private void BounceResponse(IRespondWithAProvider stub) =>
        stub.RespondWith(Response.Create().WithStatusCode(302)
            .WithHeader("Location", $"{Host.Wire.Url}/market/eligibilitycheck/?goto=%2Fprofiles%2F{SteamId}%2Finventory%2F"));

    private void StubWalletAfterTheBounce(string state) =>
        Host.Wire
            .Given(Request.Create().WithPath($"/profiles/{SteamId}/inventory/").UsingGet())
            .InScenario(Bounce)
            .WhenStateIs(state)
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "text/html")
                .WithBody(WalletPage()));

    private void StubBook(long[]? buys = null, long[]? sells = null, int currency = 18) =>
        Host.Wire
            .Given(Request.Create().WithPath("/market/orderbook").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    data = new
                    {
                        success = true,
                        data = new
                        {
                            eCurrency = currency,
                            rgCompactBuyOrders = buys ?? [19400, 3, 19200, 315],
                            rgCompactSellOrders = sells ?? [22500, 114, 22600, 91],
                        },
                    },
                })));

    private void StubInventory(string json, int appId = 730) =>
        Host.Wire
            .Given(Request.Create().WithPath($"/inventory/{SteamId}/{appId}/2").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody(json));

    private static IOperator Steam(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IOperatorRegistry>().Get(OperatorId.Steam);

    // Steam trading needs no credential of its own - the account it trades on is the one the app is signed into - so the
    // thing to send the user to is /steam, not a key field this venue does not have.
    [Test]
    public async Task CheckReadiness_WithoutASteamSession_IsNotConfigured()
    {
        using var scope = Host.CreateScope();

        var readiness = await Steam(scope).CheckReadinessAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.Configured, Is.False);
            Assert.That(readiness.Problems.Select(p => p.DeepLink), Does.Contain("/steam"));
        }
    }

    // Acknowledging the risk is the whole of this venue's setup - there is no credential to add - so an unacknowledged gate
    // is "not set up" rather than a problem to fix somewhere else. And off has to mean silent, not merely "places no
    // orders": every request here is undocumented access to the user's main account, so a venue they have not agreed to
    // must not be touched even to check on itself.
    [Test]
    public async Task CheckReadiness_WithoutAcceptedTerms_IsNotConfigured_AndTouchesSteamNotAtAll()
    {
        await Host.ConnectSteamAsync();
        StubWallet();
        using var scope = Host.CreateScope();

        var readiness = await Steam(scope).CheckReadinessAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.Configured, Is.False);
            Assert.That(readiness.Problems.Select(p => p.MessageKey), Does.Contain("operators.steam.noConsent"));
            Assert.That(Host.Wire.LogEntries, Is.Empty);
        }
    }

    // Every Steam market write needs a mobile confirmation, and auto-confirm stays paused until the authenticator is
    // backed up - so a venue that cannot confirm cannot trade, and says so once rather than leaving an unconfirmed order
    // hanging every cycle. Configured but not ready: the user has done the setup, there is just one thing left.
    [Test]
    public async Task CheckReadiness_WithoutAConfirmableAuthenticator_NeedsAttention()
    {
        await Host.ConnectSteamAsync();
        await Host.AcceptSteamTermsAsync();
        StubWallet();
        using var scope = Host.CreateScope();

        var readiness = await Steam(scope).CheckReadinessAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.Configured, Is.True);
            Assert.That(readiness.IsReady, Is.False);
            Assert.That(readiness.Problems.Select(p => p.MessageKey), Does.Contain("operators.steam.noConfirmations"));
            Assert.That(readiness.Problems.Select(p => p.DeepLink), Does.Contain("/steam"));
        }
    }

    [Test]
    public async Task CheckReadiness_WithASessionAndAWallet_IsReady()
    {
        await Host.EnableSteamMarketAsync();
        StubWallet();
        using var scope = Host.CreateScope();

        var readiness = await Steam(scope).CheckReadinessAsync();

        Assert.That(readiness.IsReady, Is.True);
    }

    // The verdict is one Steam account's, and it used to be one slot for the whole app. With a profile per Steam account
    // that slot would let one account's refusal ground another's trading, which is why it is keyed by SteamID.
    [Test]
    public async Task CheckReadiness_WhenAnotherSteamAccountIsBarred_StaysReady()
    {
        await Host.EnableSteamMarketAsync();
        StubWallet();
        Host.Services.GetRequiredService<SteamEligibilityCache>().Set(SteamId + 1, new SteamEligibility(false, null));
        using var scope = Host.CreateScope();

        var readiness = await Steam(scope).CheckReadinessAsync();

        Assert.That(readiness.IsReady, Is.True);
    }

    // A wallet we cannot read is not just a missing balance: it is the only statement of this account's tick, fee split
    // and listing minimum, so nothing can be priced until it arrives.
    [Test]
    public async Task CheckReadiness_WhenSteamServesNoWallet_NeedsAttention()
    {
        await Host.EnableSteamMarketAsync();
        Host.Wire
            .Given(Request.Create().WithPath($"/profiles/{SteamId}/inventory/").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("<html>signed out</html>"));
        using var scope = Host.CreateScope();

        var readiness = await Steam(scope).CheckReadinessAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.Configured, Is.True);
            Assert.That(readiness.IsReady, Is.False);
        }
    }

    // Steam gates its market and inventory pages behind /market/eligibilitycheck/, which hands out a webTradeEligibility
    // cookie and points back at where you were going. The Steam Market probes watched that bounce forever and blamed Steam; the cause was
    // this client dropping the one cookie the gate exists to hand out.
    [Test]
    public async Task CheckReadiness_WhenSteamBouncesThroughItsEligibilityGate_PassesItAndReadsTheWallet()
    {
        await Host.EnableSteamMarketAsync();
        StubEligibilityGate();
        StubInventoryBounceThen("passed");
        StubWalletAfterTheBounce("passed");
        using var scope = Host.CreateScope();

        var readiness = await Steam(scope).CheckReadinessAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.IsReady, Is.True);
            // The tick only exists on a wallet, so it is what proves the read got through rather than being skipped.
            Assert.That(Steam(scope).Rules.PriceTick, Is.EqualTo(1m));
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/market/eligibilitycheck/").UsingGet()), Is.Not.Empty);
        }
    }

    // A gate that grants nothing must leave the request bounced rather than retrying it forever.
    [Test]
    public async Task CheckReadiness_WhenTheGateGrantsNoCookie_ReportsTheVenueUnreachable()
    {
        await Host.EnableSteamMarketAsync();
        StubEligibilityGate(granting: false);
        StubInventoryAlwaysBounces();
        using var scope = Host.CreateScope();

        var readiness = await Steam(scope).CheckReadinessAsync();

        Assert.That(readiness.Problems.Select(p => p.MessageKey), Does.Contain("operators.steam.unreachable"));
    }

    // The cookie the gate hands out is the only statement anywhere of whether this account may use the market at all, so
    // without reading it the first refusal a user sees is their own first listing failing.
    [Test]
    public async Task CheckReadiness_WhenSteamSaysTheAccountCannotUseTheMarketYet_NeedsAttentionAndNamesWhen()
    {
        var allowedAt = new DateTimeOffset(2026, 9, 20, 11, 33, 0, TimeSpan.Zero);
        await Host.EnableSteamMarketAsync();
        StubEligibilityGate(verdict: $@"{{""allowed"":0,""allowed_at_time"":{allowedAt.ToUnixTimeSeconds()}}}");
        StubInventoryBounceThen("passed");
        StubWalletAfterTheBounce("passed");
        using var scope = Host.CreateScope();

        var readiness = await Steam(scope).CheckReadinessAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.IsReady, Is.False);
            Assert.That(readiness.Problems.Select(p => p.MessageKey), Does.Contain("operators.steam.notMarketEligible"));
            Assert.That(
                readiness.Problems[0].Message,
                Does.Contain(allowedAt.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture)));
        }
    }

    // steamguard_required_days reads exactly like a countdown and is a policy constant - it says 15 on an account that has
    // been eligible for years. Taking it for a countdown would ground every account on the platform, so it is not read.
    [Test]
    public async Task CheckReadiness_WhenSteamStatesItsGuardPolicyButAllowsTheAccount_StaysReady()
    {
        await Host.EnableSteamMarketAsync();
        StubEligibilityGate(
            verdict: @"{""allowed"":1,""allowed_at_time"":0,""steamguard_required_days"":15,""new_device_cooldown_days"":0}");
        StubInventoryBounceThen("passed");
        StubWalletAfterTheBounce("passed");
        using var scope = Host.CreateScope();

        var readiness = await Steam(scope).CheckReadinessAsync();

        Assert.That(readiness.IsReady, Is.True);
    }

    // A verdict we cannot parse is not a refusal: a Steam format change must not ground a venue that is working.
    [Test]
    public async Task CheckReadiness_WhenTheEligibilityVerdictIsUnreadable_DoesNotTreatItAsARefusal()
    {
        await Host.EnableSteamMarketAsync();
        StubEligibilityGate(verdict: "not json at all");
        StubInventoryBounceThen("passed");
        StubWalletAfterTheBounce("passed");
        using var scope = Host.CreateScope();

        var readiness = await Steam(scope).CheckReadinessAsync();

        Assert.That(readiness.IsReady, Is.True);
    }

    // The request carries the user's session, so a redirect naming somewhere else is not a reason to hand that session to
    // somewhere else - however much the path looks like Steam's own gate.
    [Test]
    public async Task CheckReadiness_WhenTheGateIsOnAnotherHost_DoesNotFollowItWithTheSession()
    {
        await Host.EnableSteamMarketAsync();
        Host.Wire
            .Given(Request.Create().WithPath($"/profiles/{SteamId}/inventory/").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(302)
                .WithHeader("Location", "https://example.invalid/market/eligibilitycheck/?goto=%2F"));
        using var scope = Host.CreateScope();

        var readiness = await Steam(scope).CheckReadinessAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.Problems.Select(p => p.MessageKey), Does.Contain("operators.steam.unreachable"));
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/market/eligibilitycheck/").UsingGet()), Is.Empty);
        }
    }

    // Every market read carries the same session markers the confirmation path sends. Pinned because S1 dropped
    // mobileClient on the reasoning that it announces the phone app: Steam then answered this page with a 302 to the login
    // page while serving it anonymously, and the card reported a connection problem.
    [Test]
    public async Task MarketReads_CarryTheSameSessionMarkersTheConfirmationPathDoes()
    {
        await Host.EnableSteamMarketAsync();
        StubWallet();
        using var scope = Host.CreateScope();

        await Steam(scope).CheckReadinessAsync();

        var cookie = string.Join("; ", Host.Wire
            .FindLogEntries(Request.Create().WithPath($"/profiles/{SteamId}/inventory/").UsingGet())
            [0].RequestMessage!.Headers!["Cookie"]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(cookie, Does.Contain("mobileClient=android"));
            Assert.That(cookie, Does.Contain($"steamLoginSecure={SteamId}%7C%7C"));
        }
    }

    // Steam answers this page with a redirect to the login page when it will not take the cookie for the web audience, and
    // Refit turns any non-2xx into a throw. Letting that out reached the user as a generic "check your connection" from the
    // card, which named neither the venue nor the cause.
    [TestCase(302)]
    [TestCase(401)]
    [TestCase(403)]
    public async Task CheckReadiness_WhenSteamRefusesTheInventoryPage_SaysSoInsteadOfThrowing(int status)
    {
        await Host.EnableSteamMarketAsync();
        Host.Wire
            .Given(Request.Create().WithPath($"/profiles/{SteamId}/inventory/").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(status));
        using var scope = Host.CreateScope();

        var readiness = await Steam(scope).CheckReadinessAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.IsReady, Is.False);
            Assert.That(readiness.Problems.Select(p => p.MessageKey), Does.Contain("operators.steam.unreachable"));
        }
    }

    [Test]
    public async Task CheckReadiness_WalletCurrencyThisBuildCannotName_NeedsAttention()
    {
        await Host.EnableSteamMarketAsync();
        StubWallet(currency: 999);
        using var scope = Host.CreateScope();

        var readiness = await Steam(scope).CheckReadinessAsync();

        Assert.That(readiness.Problems.Select(p => p.MessageKey), Does.Contain("operators.steam.unknownCurrency"));
    }

    [Test]
    public async Task GetBalance_ReportsTheWalletInMajorUnitsAndItsOwnCurrency()
    {
        await Host.ConnectSteamAsync();
        StubWallet();
        using var scope = Host.CreateScope();

        var balance = await ((IOperatorAccount)Steam(scope)).GetBalanceAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(balance.Amount, Is.EqualTo(247m));
            Assert.That(balance.CurrencyCode, Is.EqualTo("uah"));
        }
    }

    // The measurement the adapter exists to respect: on UAH the tick is a whole hryvnia. A hardcoded 0.01 would have
    // Steam reject or silently round every order the bot places. The listing floor is gross, like every other price the
    // engine sees - 3.00 to the buyer, not the 1.00 the seller has to receive.
    [Test]
    public async Task Rules_TakeTheTickAndTheGrossListingFloorFromTheWallet()
    {
        await Host.EnableSteamMarketAsync();
        StubWallet();
        using var scope = Host.CreateScope();
        var steam = Steam(scope);
        await steam.CheckReadinessAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(steam.Rules.PriceTick, Is.EqualTo(1m));
            Assert.That(steam.Rules.MinListingPrice, Is.EqualTo(3m));
            Assert.That(steam.Rules.SupportsBuyOrders, Is.True);
            Assert.That(steam.Rules.SupportsSnipe, Is.True);
        }
    }

    // Rules is synchronous, so before any wallet has been read it can only report a placeholder. Nothing may price
    // against it, which is what readiness refusing to report ready is for.
    [Test]
    public void Rules_BeforeAnyWalletHasBeenRead_AreNotReportedAsReady()
    {
        using var scope = Host.CreateScope();

        Assert.That(Steam(scope).Rules.PriceTick, Is.EqualTo(0.01m));
    }

    [Test]
    public async Task GetBook_ParsesTheCompactLaddersIntoLevels()
    {
        await Host.ConnectSteamAsync();
        StubWallet();
        StubBook();
        using var scope = Host.CreateScope();

        var book = await ((IOperatorQuotes)Steam(scope)).GetBookAsync(Cs2Item);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(book.Bids.Select(b => b.Price), Is.EqualTo([194m, 192m]));
            Assert.That(book.Bids[0].Quantity, Is.EqualTo(3));
            Assert.That(book.Asks.Select(a => a.Price), Is.EqualTo([225m, 226m]));
            Assert.That(book.Asks[1].Quantity, Is.EqualTo(91));
        }
    }

    // Steam sends the ladders in order, but the engine's competitor selection depends on it, so the adapter imposes it.
    [Test]
    public async Task GetBook_OrdersTheLaddersEvenWhenSteamDoesNot()
    {
        await Host.ConnectSteamAsync();
        StubWallet();
        StubBook(buys: [19200, 1, 19400, 2], sells: [22600, 1, 22500, 2]);
        using var scope = Host.CreateScope();

        var book = await ((IOperatorQuotes)Steam(scope)).GetBookAsync(Cs2Item);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(book.Bids[0].Price, Is.EqualTo(194m));
            Assert.That(book.Asks[0].Price, Is.EqualTo(225m));
        }
    }

    [Test]
    public async Task GetBook_AddressesTheItemByAppIdAndHashName()
    {
        await Host.ConnectSteamAsync();
        StubWallet();
        StubBook();
        using var scope = Host.CreateScope();

        await ((IOperatorQuotes)Steam(scope)).GetBookAsync(Cs2Item);

        var request = Host.Wire.FindLogEntries(Request.Create().WithPath("/market/orderbook").UsingGet()).Single().RequestMessage!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(request.Query!["q"][0], Is.EqualTo("Load"));
            Assert.That(request.Query["qp"][0], Is.EqualTo($"[730,\"{Hash}\"]"));
            Assert.That(request.Headers!["x-valve-action-type"][0], Is.EqualTo("queryAction"));
        }
    }

    // The book answers without a session too, in an edge-derived currency that is not even stable over time. Accepting
    // one would read as a tenfold price move with nothing on screen to explain it.
    [Test]
    public async Task GetBook_QuotedInACurrencyThatIsNotTheWallets_Refuses()
    {
        await Host.ConnectSteamAsync();
        StubWallet(currency: 18);
        StubBook(currency: 6);
        using var scope = Host.CreateScope();

        await Assert.ThatAsync(
            async () => await ((IOperatorQuotes)Steam(scope)).GetBookAsync(Cs2Item),
            Throws.TypeOf<InvalidOperationException>());
    }

    // A market purchase is locked on both tradable and marketable for seven days. Reporting the lock is what lets the
    // sell path defer the listing instead of having Steam reject it.
    [Test]
    public async Task GetInventory_ReportsALockedCopyAsUnmarketable()
    {
        await Host.ConnectSteamAsync();
        StubInventory("""
            {"success":1,"assets":[
               {"assetid":"11","classid":"c1","instanceid":"0"},
               {"assetid":"12","classid":"c2","instanceid":"0"}],
             "descriptions":[
               {"classid":"c1","instanceid":"0","market_hash_name":"Free To Trade","tradable":1,"marketable":1},
               {"classid":"c2","instanceid":"0","market_hash_name":"Bought Yesterday","tradable":0,"marketable":0}],
             "more_items":0}
            """);
        using var scope = Host.CreateScope();

        var inventory = await ((IOperatorInventory)Steam(scope)).GetInventoryAsync([Cs2Item]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(inventory.Single(i => i.AssetId == 11), Is.EqualTo(new InventoryItem(11, "Free To Trade", true, true, "730")));
            Assert.That(inventory.Single(i => i.AssetId == 12).Marketable, Is.False);
        }
    }

    [Test]
    public async Task GetInventory_AssetWithNoDescription_IsSkippedRatherThanNamedWrongly()
    {
        await Host.ConnectSteamAsync();
        StubInventory("""
            {"success":1,"assets":[{"assetid":"11","classid":"c1","instanceid":"0"},{"assetid":"12","classid":"missing","instanceid":"0"}],
             "descriptions":[{"classid":"c1","instanceid":"0","market_hash_name":"Named","tradable":1,"marketable":1}],
             "more_items":0}
            """);
        using var scope = Host.CreateScope();

        var inventory = await ((IOperatorInventory)Steam(scope)).GetInventoryAsync([Cs2Item]);

        Assert.That(inventory.Select(i => i.AssetId), Is.EqualTo([11L]));
    }

    [Test]
    public async Task GetInventory_EmptyInventory_HasNoAssetsArrayAtAll()
    {
        await Host.ConnectSteamAsync();
        StubInventory("""{"success":1,"total_inventory_count":0}""");
        using var scope = Host.CreateScope();

        Assert.That(await ((IOperatorInventory)Steam(scope)).GetInventoryAsync([Cs2Item]), Is.Empty);
    }

    // Only the apps the caller actually holds items on: a CS2-only user must not pay for four inventory reads a cycle.
    [Test]
    public async Task GetInventory_ReadsOnlyTheAppsInPlay()
    {
        await Host.ConnectSteamAsync();
        StubInventory("""{"success":1,"total_inventory_count":0}""");
        using var scope = Host.CreateScope();

        await ((IOperatorInventory)Steam(scope)).GetInventoryAsync([Cs2Item]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath($"/inventory/{SteamId}/730/2").UsingGet()), Has.Count.EqualTo(1));
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath($"/inventory/{SteamId}/570/2").UsingGet()), Is.Empty);
        }
    }

    [Test]
    public async Task GetQuotes_SummarisesEachItemsBookAsBestAskAndBestBid()
    {
        await Host.ConnectSteamAsync();
        StubWallet();
        StubBook();
        using var scope = Host.CreateScope();

        var quotes = await ((IOperatorQuotes)Steam(scope)).GetQuotesAsync([Cs2Item]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(quotes[Hash].Price, Is.EqualTo(225m));
            Assert.That(quotes[Hash].Bid, Is.EqualTo(194m));
        }
    }

    [Test]
    public async Task GetQuotes_ItemWithAnEmptyBook_HasNeitherSide()
    {
        await Host.ConnectSteamAsync();
        StubWallet();
        StubBook(buys: [], sells: []);
        using var scope = Host.CreateScope();

        var quotes = await ((IOperatorQuotes)Steam(scope)).GetQuotesAsync([Cs2Item]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(quotes[Hash].Price, Is.Null);
            Assert.That(quotes[Hash].Bid, Is.Null);
        }
    }

    // Measured 2026-09-19: QueryPriceHistory answers, so the hints are real. An empty series still means "no hints" rather
    // than a zeroed range, because a median of nothing is not a price.
    [Test]
    public async Task GetHistory_WhenSteamHasNoSalesToReport_ReportsNothing()
    {
        await Host.EnableSteamMarketAsync();
        Host.Wire
            .Given(Request.Create().WithPath("/market/actions").WithParam("q", "QueryPriceHistory").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody("""{"data":{"ecurrency":18,"prices":[]}}"""));
        using var scope = Host.CreateScope();

        Assert.That(await ((IOperatorQuotes)Steam(scope)).GetHistoryAsync(Cs2Item), Is.Null);
    }

    // The "pick from what I own" dialog has no items in play to narrow by, so every app has to be asked.
    [Test]
    public async Task GetAllInventory_ReadsEveryAppTheProductCovers()
    {
        await Host.ConnectSteamAsync();
        foreach (var appId in new[] { 730, 570, 252490, 440 })
        {
            StubInventory("""{"success":1,"total_inventory_count":0}""", appId);
        }

        using var scope = Host.CreateScope();

        await ((IOperatorInventory)Steam(scope)).GetAllInventoryAsync();

        Assert.That(
            new[] { 730, 570, 252490, 440 }.Select(a =>
                Host.Wire.FindLogEntries(Request.Create().WithPath($"/inventory/{SteamId}/{a}/2").UsingGet()).Count),
            Is.All.EqualTo(1));
    }

    // Steam is the custody: there is no mirror of our holdings for it to go and re-read, so this costs nothing.
    [Test]
    public async Task RefreshInventory_MakesNoRequestAtAll()
    {
        await Host.ConnectSteamAsync();
        using var scope = Host.CreateScope();

        await ((IOperatorInventory)Steam(scope)).RefreshInventoryAsync([Cs2Item]);

        Assert.That(Host.Wire.LogEntries, Is.Empty);
    }

    // Steam has no per-venue credential to check: the account it trades on is the one the app is signed into.
    [Test]
    public async Task ResolveOwnerSteamId_IsWhicheverAccountTheAppIsSignedInto()
    {
        await Host.ConnectSteamAsync();
        using var scope = Host.CreateScope();

        Assert.That(await ((IOperatorAccount)Steam(scope)).ResolveOwnerSteamIdAsync("ignored"), Is.EqualTo(SteamId));
    }

    [Test]
    public void GetBalance_WithoutASession_Refuses()
    {
        using var scope = Host.CreateScope();

        Assert.That(
            async () => await ((IOperatorAccount)Steam(scope)).GetBalanceAsync(),
            Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    public async Task GetBalance_WalletCurrencyThisBuildCannotName_Refuses()
    {
        await Host.ConnectSteamAsync();
        StubWallet(currency: 999);
        using var scope = Host.CreateScope();

        await Assert.ThatAsync(
            async () => await ((IOperatorAccount)Steam(scope)).GetBalanceAsync(),
            Throws.TypeOf<InvalidOperationException>());
    }

    // Nothing above the adapter may parse an OperatorRef, so the venue is the only thing that can reject a bogus one
    // before a rule is stored that could never trade.
    [TestCase("730", true)]
    [TestCase("440", true)]
    [TestCase("9999", false)]
    [TestCase("cs2", false)]
    [TestCase(null, false)]
    public void OwnsRef_AcceptsOnlyTheAppIdsTheProductCovers(string? operatorRef, bool owned)
    {
        using var scope = Host.CreateScope();

        Assert.That(Steam(scope).OwnsRef(operatorRef), Is.EqualTo(owned));
    }

    [Test]
    public void Parse_ItemWithoutAnAppRef_Refuses()
    {
        using var scope = Host.CreateScope();

        Assert.That(
            () => Steam(scope).ItemUrl(new ItemRef(Hash)),
            Throws.TypeOf<DomainException>());
    }

    [Test]
    public async Task Parse_StampsTheAppIdAsTheOperatorRef()
    {
        using var scope = Host.CreateScope();

        var item = Steam(scope).Parse(new Uri($"https://steamcommunity.com/market/listings/570/{Uri.EscapeDataString("Inscribed Blades")}"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(item.OperatorRef, Is.EqualTo("570"));
            Assert.That(item.MarketHashName, Is.EqualTo("Inscribed Blades"));
            Assert.That(Steam(scope).RefLabel("570"), Is.EqualTo("Dota 2"));
        }
    }

    // Measured 2026-09-19: /market/listings/730/G180D20900A3004 is a market_bucket_group_id, and that group spans every
    // wear of the skin. Watching it would mean guessing which wear the user meant, at four different prices.
    [Test]
    public void Parse_AGroupedMarketPage_IsRefusedWithWhatToDoInstead()
    {
        using var scope = Host.CreateScope();
        var link = new Uri("https://steamcommunity.com/market/listings/730/G180D20900A3004?category_Type=CSGO_Type_Rifle");

        using (Assert.EnterMultipleScope())
        {
            // Claimed, so the user is told what is wrong rather than that no venue recognises a steamcommunity.com link.
            Assert.That(Steam(scope).Owns(link), Is.True);
            Assert.That(
                () => Steam(scope).Parse(link),
                Throws.TypeOf<DomainException>().With.Message.Contains("every wear"));
        }
    }

    // Steam's updated marketplace gives the user nothing but this: a group id plus the wear as a category_* filter. Measured
    // 2026-09-19 on the real link - G182720F20A3004 + category_Exterior=WearCategory2 returns 20 listings, all of them
    // SG 553 | Safari Print (Field-Tested).
    [Test]
    public async Task ResolveLink_AGroupedPageFilteredToOneWear_BecomesThatItem()
    {
        await Host.EnableSteamMarketAsync();
        StubGroupListings("SG 553 | Safari Print (Field-Tested)", "SG 553 | Safari Print (Field-Tested)");
        using var scope = Host.CreateScope();
        var resolver = (IOperatorLinkResolver)Steam(scope);

        var item = await resolver.ResolveLinkAsync(
            new Uri("https://steamcommunity.com/market/listings/730/G182720F20A3004?category_Exterior=WearCategory2&appid=730"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(item!.MarketHashName, Is.EqualTo("SG 553 | Safari Print (Field-Tested)"));
            Assert.That(item.OperatorRef, Is.EqualTo("730"));
        }
    }

    // No wear filter, so the group answers with several items. Picking one would watch a skin the user did not choose.
    [Test]
    public async Task ResolveLink_AGroupedPageCoveringSeveralWears_ResolvesToNothing()
    {
        await Host.EnableSteamMarketAsync();
        StubGroupListings("SG 553 | Safari Print (Field-Tested)", "SG 553 | Safari Print (Minimal Wear)");
        using var scope = Host.CreateScope();
        var resolver = (IOperatorLinkResolver)Steam(scope);

        var item = await resolver.ResolveLinkAsync(
            new Uri("https://steamcommunity.com/market/listings/730/G182720F20A3004?category_Type=CSGO_Type_Rifle"));

        Assert.That(item, Is.Null);
    }

    private void StubGroupListings(params string[] hashNames) =>
        Host.Wire
            .Given(Request.Create().WithPath("/market/actions").WithParam("q", "QueryListingsForItem").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    data = new
                    {
                        total_count = 119247,
                        listings = hashNames.Select((name, i) => new
                        {
                            listingid = $"listing-{i}",
                            unPricePerUnit = 100,
                            unFeePerUnit = 0,
                            description = new { market_hash_name = name, market_name_inside_group = "Field-Tested" },
                        }),
                    },
                })));

    [Test]
    public void Owns_DoesNotClaimTheOtherVenuesHosts()
    {
        using var scope = Host.CreateScope();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Steam(scope).Owns(new Uri("https://market.csgo.com/en/AK-47")), Is.False);
            Assert.That(() => Steam(scope).Parse(new Uri("https://steamcommunity.com/market/search")), Throws.TypeOf<DomainException>());
        }
    }

    // Steam addresses pictures by icon hash, which an ItemRef cannot carry, so until some read has described the item
    // null is the honest answer - a fabricated URL would render as a broken image on every row. The item here is one no
    // other test describes: the cache is process-wide on purpose, so a shared name would be answered by their reads.
    [Test]
    public void ImageUrl_BeforeAnyDescriptionHasBeenRead_IsNull()
    {
        using var scope = Host.CreateScope();

        Assert.That(Steam(scope).ImageUrl(new ItemRef("Never Described (Factory New)", null, "730"), 128), Is.Null);
    }

    // The inventory read is where a sell row's thumbnail comes from: one call already carries every owned item's icon.
    [Test]
    public async Task ImageUrl_AfterTheInventoryRead_AddressesTheIconTheDescriptionCarried()
    {
        await Host.ConnectSteamAsync();
        StubInventory($$"""
            {"success":1,"assets":[{"assetid":"11","classid":"c1","instanceid":"0"}],
             "descriptions":[{"classid":"c1","instanceid":"0","market_hash_name":"{{Hash}}","icon_url":"iconhash123","tradable":1,"marketable":1}],
             "more_items":0}
            """);
        using var scope = Host.CreateScope();
        await ((IOperatorInventory)Steam(scope)).GetInventoryAsync([Cs2Item]);

        Assert.That(
            Steam(scope).ImageUrl(Cs2Item, 128)?.AbsoluteUri,
            Is.EqualTo("https://community.cloudflare.steamstatic.com/economy/image/iconhash123/128fx128f"));
    }

    // A description without an icon must not become a URL with a hole in it.
    [Test]
    public async Task ImageUrl_WhenTheDescriptionCarriesNoIcon_StaysNull()
    {
        const string iconless = "Iconless (Well-Worn)";
        await Host.ConnectSteamAsync();
        StubInventory($$"""
            {"success":1,"assets":[{"assetid":"11","classid":"c1","instanceid":"0"}],
             "descriptions":[{"classid":"c1","instanceid":"0","market_hash_name":"{{iconless}}","tradable":1,"marketable":1}],
             "more_items":0}
            """);
        using var scope = Host.CreateScope();
        await ((IOperatorInventory)Steam(scope)).GetInventoryAsync([Cs2Item]);

        Assert.That(Steam(scope).ImageUrl(new ItemRef(iconless, null, "730"), 128), Is.Null);
    }

    // An item from another app is a different cache key, so one game's icon may never answer for another's.
    [Test]
    public async Task ImageUrl_ForAnItemInAnotherApp_IsNotTheOneJustLearned()
    {
        await Host.ConnectSteamAsync();
        StubInventory($$"""
            {"success":1,"assets":[{"assetid":"11","classid":"c1","instanceid":"0"}],
             "descriptions":[{"classid":"c1","instanceid":"0","market_hash_name":"{{Hash}}","icon_url":"iconhash123","tradable":1,"marketable":1}],
             "more_items":0}
            """);
        using var scope = Host.CreateScope();
        await ((IOperatorInventory)Steam(scope)).GetInventoryAsync([Cs2Item]);

        Assert.That(Steam(scope).ImageUrl(new ItemRef(Hash, null, "570"), 128), Is.Null);
    }
}