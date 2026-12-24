using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Operators;
using SkinAuto.Client.Shell.Features.Operators.ResolveOperator;
using SkinAuto.Client.Shell.Features.Operators.Steam;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Operators;

public class OperatorEndpointTests : IntegrationTest
{
    private void StubTestOk(bool tradeCheck = true) =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/test").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody($$$"""
                    {"success":true,"status":{"user_token":true,"trade_check":{{{tradeCheck.ToString().ToLowerInvariant()}}},"site_online":true,"site_notmpban":true,"steam_web_api_key":true}}
                    """));

    private void StubBalance(string money = "12.5", string currency = "EUR") =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/get-money").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody($$"""{"success":true,"money":{{money}},"currency":"{{currency}}"}"""));

    private Task<List<OperatorResponse>?> ListAsync() => Client.GetFromJsonAsync<List<OperatorResponse>>("/api/operators");

    // By id, never by index: the list is registration order, and a venue added later would silently shift the asserts.
    private static OperatorResponse Venue(List<OperatorResponse>? operators, string id) =>
        operators!.Single(o => o.Id == id);

    private static bool IsChecking(OperatorResponse? venue) => venue!.Status == "checking";

    // A venue whose market answers slowly (retried 500s included) reads "checking" until its first check lands.
    private async Task<OperatorResponse?> SettledTmAsync()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var venue = await TmAsync();
        while (IsChecking(venue) && clock.Elapsed < TimeSpan.FromSeconds(20))
        {
            await Task.Delay(250);
            venue = await TmAsync();
        }

        return venue;
    }

    private Task<OperatorResponse?> TmAsync() => Client.GetFromJsonAsync<OperatorResponse>("/api/operators/tm");

    private Task<SteamOperatorResponse?> SteamAsync() =>
        Client.GetFromJsonAsync<SteamOperatorResponse>("/api/operators/steam");

    [Test]
    public async Task List_NoCredentials_ReportsNotSetUp()
    {
        var operators = await ListAsync();

        Assert.That(operators!.Select(o => o.Id), Is.EquivalentTo(["tm", "steam"]));
        var tm = Venue(operators, "tm");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(tm.Status, Is.EqualTo("not_set_up"));
            Assert.That(tm.Currency, Is.Null);
            Assert.That(tm.Balance, Is.Null);
            Assert.That(tm.PriceTick, Is.EqualTo(0.01m));
            Assert.That(tm.Problems, Is.Not.Empty);
        }
    }

    // Steam trading is undocumented web access against the user's main account, so it arrives switched off and points
    // them at /steam rather than at a credential field it does not have.
    [Test]
    public async Task List_Steam_ArrivesDisabledAndUnconnected()
    {
        var operators = await ListAsync();

        var steam = Venue(operators, "steam");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(steam.Enabled, Is.False);
            Assert.That(Venue(operators, "tm").Enabled, Is.True);
            Assert.That(steam.Status, Is.EqualTo("not_set_up"));
            Assert.That(steam.Problems.Select(p => p.DeepLink), Does.Contain("/steam"));
        }
    }

    // Capability by interface test, not by configuration: Steam has nothing resembling a push feed, so its card must
    // show no feed control at all rather than one stuck off.
    [Test]
    public async Task List_Steam_ReportsNoFeedCapability()
    {
        var operators = await ListAsync();

        var steam = Venue(operators, "steam");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(steam.SupportsLiveFeed, Is.False);
            // Idle rather than absent: a venue with no feed still has an answer to "what is the bot doing with it".
            Assert.That(steam.Activity, Is.EqualTo("idle"));
        }
    }

    // Regression: the feed used to be a standalone singleton, so `venue is IOperatorFeed` was false for every venue
    // and the card silently hid the control that turns it off. Capability only - whether a socket is up is not something
    // the row reports any more, because it was never a thing the user could act on.
    [Test]
    public async Task List_TmStreams_SoItReportsTheFeedCapability()
    {
        var operators = await ListAsync();

        var tm = Venue(operators, "tm");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(tm.SupportsLiveFeed, Is.True);
            Assert.That(tm.Activity, Is.EqualTo("idle"));
        }
    }

    // The key is set and the venue is happy, so the card can show real money in the venue's own currency.
    [Test]
    public async Task Get_Configured_ReportsReadyWithBalanceAndCurrency()
    {
        await Host.SetMarketKeyAsync();
        StubTestOk();
        StubBalance();

        var tm = await TmAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tm!.Status, Is.EqualTo("ready"));
            Assert.That(tm.Balance, Is.EqualTo(12.5m));
            Assert.That(tm.Currency, Is.EqualTo("eur"));
            Assert.That(tm.Problems, Is.Empty);
        }
    }

    // market.com behind its CDN can take 30 s to answer; the card says it is checking instead of holding the page.
    [Test]
    public async Task Get_WhileTheMarketIsSlow_AnswersAtOnce_ThenShowsTheResultOnceItArrives()
    {
        await Host.SetMarketKeyAsync();
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/test").UsingGet())
            .RespondWith(Response.Create().WithDelay(TimeSpan.FromSeconds(5)).WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":true,"status":{"user_token":true,"trade_check":true,"site_online":true,"site_notmpban":true,"steam_web_api_key":true}}"""));
        StubBalance();

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var first = await TmAsync();
        var firstTook = clock.Elapsed;
        var later = first;
        while (IsChecking(later) && clock.Elapsed < TimeSpan.FromSeconds(20))
        {
            await Task.Delay(250);
            later = await TmAsync();
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstTook, Is.LessThan(TimeSpan.FromSeconds(4)));
            Assert.That(IsChecking(first), Is.True);
            Assert.That(first!.Problems, Is.Empty);
            Assert.That(IsChecking(later), Is.False);
        }
    }

    // A venue holds its own wallet and nothing sums two of them, so a balance that cannot be read is a blank on that row
    // rather than an error on the page - the status and the currency are still worth showing.
    [Test]
    public async Task Get_BalanceUnreadable_LeavesTheRowReadyWithNoAmount()
    {
        await Host.SetMarketKeyAsync();
        StubTestOk();
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/get-money").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(500));

        var tm = await TmAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tm!.Status, Is.EqualTo("ready"));
            Assert.That(tm.Balance, Is.Null);
        }
    }

    // market.com regularly answers a balance call with a slow 500; one failed check must not take the money off the card.
    [Test]
    public async Task Get_BalanceUnreadableAfterOneWasRead_ShowsTheLastOne()
    {
        await Host.SetMarketKeyAsync();
        StubTestOk();
        StubBalance(money: "42.5");
        await TmAsync();
        Host.ResetStubs();
        StubTestOk();
        // A refusal rather than a 500, which would also trip the shared circuit breaker for the tests after this one.
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/get-money").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":false,"error":"temporarily unavailable"}"""));

        var tm = await TmAsync();

        Assert.That(tm!.Balance, Is.EqualTo(42.5m));
    }

    // The cache outlives the request that first resolved it. When the request scope disposed it, every later check was
    // cancelled at birth and the card froze on its first answer - a slow first balance call never showed at all.
    [Test]
    public async Task Get_AfterTheFirstRequest_LaterChecksStillReachTheMarket()
    {
        await Host.SetMarketKeyAsync();
        StubTestOk();
        StubBalance(money: "12.5");
        await SettledTmAsync();
        Host.ResetStubs();
        StubTestOk();
        StubBalance(money: "99");

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var tm = await TmAsync();
        while (tm!.Balance != 99m && clock.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(250);
            tm = await TmAsync();
        }

        Assert.That(tm.Balance, Is.EqualTo(99m));
    }

    // A paused venue is not asked for its money either: it prices nothing, so there is nothing the answer could be for.
    [Test]
    public async Task Get_PausedVenue_IsNotAskedForItsBalance()
    {
        await Host.SetMarketKeyAsync();
        StubTestOk();
        StubBalance();
        await Client.PutAsJsonAsync("/api/operators/tm", new { PollIntervalSeconds = 30, LiveFeedEnabled = true, Enabled = false });
        Host.ResetStubs();
        StubTestOk();
        StubBalance();

        var tm = await TmAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tm!.Status, Is.EqualTo("paused"));
            Assert.That(tm.Balance, Is.Null);
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/get-money").UsingGet()), Is.Empty);
        }
    }

    [Test]
    public async Task Get_ConfiguredButTradeCheckFails_ReportsNeedsAttention()
    {
        await Host.SetMarketKeyAsync();
        StubTestOk(tradeCheck: false);

        var tm = await TmAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tm!.Status, Is.EqualTo("needs_attention"));
            Assert.That(tm.Problems, Is.Not.Empty);
            Assert.That(tm.Problems[0].MessageKey, Is.Not.Empty);
        }
    }

    // A venue we cannot reach at all must read as needing attention, not fail the page.
    [Test]
    public async Task Get_VenueUnreachable_ReportsNeedsAttention()
    {
        await Host.SetMarketKeyAsync();
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/test").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(500));

        var tm = await SettledTmAsync();

        Assert.That(tm!.Status, Is.EqualTo("needs_attention"));
    }

    [Test]
    public async Task Update_Settings_PersistsAndReportsPausedWhenDisabled()
    {
        await Host.SetMarketKeyAsync();
        StubTestOk();
        StubBalance();

        var response = await Client.PutAsJsonAsync("/api/operators/tm", new
        {
            PollIntervalSeconds = 45,
            LiveFeedEnabled = false,
            Enabled = false,
        });
        var updated = await response.Content.ReadFromJsonAsync<OperatorResponse>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(updated!.PollIntervalSeconds, Is.EqualTo(45));
            Assert.That(updated.LiveFeedEnabled, Is.False);
            Assert.That(updated.Status, Is.EqualTo("paused"));
        }

        var reread = await TmAsync();
        Assert.That(reread!.PollIntervalSeconds, Is.EqualTo(45));
    }

    [Test]
    public async Task Update_IntervalBelowOneSecond_IsRejected()
    {
        var response = await Client.PutAsJsonAsync("/api/operators/tm", new
        {
            PollIntervalSeconds = 0,
            LiveFeedEnabled = true,
            Enabled = true,
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await response.ProblemDetailAsync(), Is.EqualTo("Polling interval must be at least 1 second."));
            Assert.That((await Client.JsonAsync("/api/operators")).EnumerateArray().Single(o => o.GetProperty("id").GetString() == "tm").GetProperty("pollIntervalSeconds").GetDouble(), Is.EqualTo(10));
        }
    }

    [Test]
    public async Task SetCredentials_ValidKey_TurnsTheVenueReady()
    {
        StubTestOk();
        StubBalance();
        // The venue is asked who owns the key before it is stored, so a key for someone else's account cannot be saved.
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/get-my-steam-id").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":true,"steamid64":"76561197960287930"}"""));

        var response = await Client.PutAsJsonAsync("/api/operators/tm/credentials", new { ApiKey = "a-real-key" });
        var tm = await response.Content.ReadFromJsonAsync<OperatorResponse>();

        Assert.That(tm!.Status, Is.EqualTo("ready"));
    }

    [Test]
    public async Task SetCredentials_UnreadableSteamSession_StillSucceeds()
    {
        StubTestOk();
        StubBalance();
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/get-my-steam-id").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":true,"steamid64":"76561197960287930"}"""));
        using (var scope = Host.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ISecretStore>()
                .SetAsync(SecretNames.SteamMobileRefreshToken, "not-a-jwt");
        }

        var response = await Client.PutAsJsonAsync("/api/operators/tm/credentials", new { ApiKey = "a-real-key" });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString(), Is.EqualTo("ready"));
        }
    }

    // The market rejects a bad key with a 401, which must read as invalid rather than "unreachable".
    [Test]
    public async Task SetCredentials_InvalidKey_Rejected_AndNotStored()
    {
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/get-my-steam-id").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(401).WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":false,"error":"Bad KEY"}"""));

        var response = await Client.PutAsJsonAsync("/api/operators/tm/credentials", new { ApiKey = "bad-key" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));

        using var scope = Host.CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<ISecretStore>()
            .GetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot));
        Assert.That(stored, Is.Null);
    }

    // One quote per watched item and a floor on how close together a venue's requests may go: a small watch list is
    // refreshed at the interval asked for, and the card says so by leaving the two numbers equal.
    [Test]
    public async Task Get_ASmallWatchList_IsRefreshedAtTheIntervalAskedFor()
    {
        await Host.AddBuyItemViaDbAsync(Game.Cs2, "AK-47 | Redline");

        var tm = await TmAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tm!.WatchedItems, Is.EqualTo(1));
            Assert.That(tm.EffectiveIntervalSeconds, Is.EqualTo(tm.PollIntervalSeconds));
        }
    }

    // The number the user typed is not the number they get once the list outruns the budget, and the card has to show
    // what is actually happening rather than echo the setting back at them.
    [Test]
    public async Task Get_AWatchListThatOutrunsTheBudget_ReportsTheStretchedInterval()
    {
        for (var i = 0; i < 50; i++)
        {
            await Host.AddBuyItemViaDbAsync(Game.Cs2, $"Item {i}");
        }

        await Client.PutAsJsonAsync("/api/operators/tm", new { PollIntervalSeconds = 1, LiveFeedEnabled = true, Enabled = true });
        var tm = await TmAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tm!.WatchedItems, Is.EqualTo(50));
            Assert.That(tm.PollIntervalSeconds, Is.EqualTo(1));
            // 50 items at 250ms apart is 12.5s, and TM's book is two reads per item, so 25s - whatever the user asked for.
            Assert.That(tm.EffectiveIntervalSeconds, Is.EqualTo(25));
        }
    }

    [Test]
    public async Task Get_Steam_ReportsTermsNotYetAccepted()
    {
        var steam = await SteamAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(steam!.TermsAcceptedAt, Is.Null);
            Assert.That(steam.Operator.Enabled, Is.False);
            Assert.That(steam.Operator.PollIntervalSeconds, Is.EqualTo(10));
        }
    }

    // Trading here is allowed exactly when the risk has been acknowledged, so the settings PUT carries no flag that could
    // switch it on - which is also what stops a UI bug or a replayed request from doing so.
    [Test]
    public async Task Update_Steam_SettingsAloneDoNotTurnTheVenueOn()
    {
        var response = await Client.PutAsJsonAsync("/api/operators/steam", new { PollIntervalSeconds = 30 });
        var steam = await response.Content.ReadFromJsonAsync<SteamOperatorResponse>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(steam!.Operator.PollIntervalSeconds, Is.EqualTo(30));
            Assert.That(steam.Operator.Enabled, Is.False);
            Assert.That(steam.TermsAcceptedAt, Is.Null);
        }
    }

    // A user who has just read what this risks and accepted it did not mean "record that, and leave it off".
    [Test]
    public async Task AcceptTerms_RecordsTheDateAndTurnsTheVenueOn()
    {
        var response = await Client.PutAsync("/api/operators/steam/consent", null);
        var steam = await response.Content.ReadFromJsonAsync<SteamOperatorResponse>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(steam!.TermsAcceptedAt, Is.Not.Null);
            Assert.That(steam.Operator.Enabled, Is.True);
        }
    }

    // Settings saved afterwards leave the acknowledgement, and so the venue, exactly where they were.
    [Test]
    public async Task Update_Steam_AfterAccepting_KeepsTheVenueOn()
    {
        await Client.PutAsync("/api/operators/steam/consent", null);

        var response = await Client.PutAsJsonAsync("/api/operators/steam", new { PollIntervalSeconds = 45 });
        var steam = await response.Content.ReadFromJsonAsync<SteamOperatorResponse>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(steam!.Operator.PollIntervalSeconds, Is.EqualTo(45));
            Assert.That(steam.Operator.Enabled, Is.True);
            Assert.That(steam.TermsAcceptedAt, Is.Not.Null);
        }
    }

    // Accepting twice keeps the original date: that is the one the user actually agreed on.
    [Test]
    public async Task AcceptTerms_Twice_KeepsTheFirstDate()
    {
        var first = await (await Client.PutAsync("/api/operators/steam/consent", null))
            .Content.ReadFromJsonAsync<SteamOperatorResponse>();

        var second = await (await Client.PutAsync("/api/operators/steam/consent", null))
            .Content.ReadFromJsonAsync<SteamOperatorResponse>();

        Assert.That(second!.TermsAcceptedAt, Is.EqualTo(first!.TermsAcceptedAt));
    }

    [Test]
    public async Task Resolve_TmLink_NamesTheVenueAndTheItem()
    {
        var resolved = await Client.GetFromJsonAsync<ResolvedItemResponse>(
            "/api/operators/resolve?link=https%3A%2F%2Fmarket.csgo.com%2Fitem%2FAK-47%2520%257C%2520Redline");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(resolved!.Operator, Is.EqualTo("tm"));
            Assert.That(resolved.MarketHashName, Is.EqualTo("AK-47 | Redline"));
            Assert.That(resolved.OperatorRef, Is.EqualTo("Cs2"));
            Assert.That(resolved.Status, Is.EqualTo("not_set_up"));
            Assert.That(resolved.ImageUrl, Does.StartWith("https://cdn2.csgo.com/item/image/width=128/"));
            Assert.That(resolved.MarketUrl, Does.StartWith("https://market.csgo.com/en/"));
        }
    }

    [Test]
    public async Task Resolve_LinkNoVenueOwns_IsNoContent()
    {
        var response = await Client.GetAsync("/api/operators/resolve?link=https%3A%2F%2Fexample.com%2Fitem%2FThing");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(await response.Content.ReadAsStringAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task Resolve_NotALink_IsNoContent()
    {
        var response = await Client.GetAsync("/api/operators/resolve?link=not-a-link");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(await response.Content.ReadAsStringAsync(), Is.Empty);
        }
    }
}