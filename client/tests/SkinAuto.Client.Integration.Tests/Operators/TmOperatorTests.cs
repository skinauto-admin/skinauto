using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Operators;

public class TmOperatorTests : IntegrationTest
{
    private async Task<IServiceScope> ReadyScopeAsync()
    {
        await Host.SetMarketKeyAsync("test-key");
        await Host.ConfirmCurrencyAsync(Currency.Usd);
        return Host.CreateScope();
    }

    private static IOperator Operator(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IOperatorRegistry>().Get(OperatorId.Tm);

    // market.com prices USD in thousandths (TmUnits sends 1/1000), so the tick must be 0.001. At 0.01 the pricer cannot
    // undercut a 0.126 competitor and floors the ask to 0.12 instead of a valid sub-cent price. The venue names its
    // currency when a balance is read, which is what VenueCurrencyState carries into the synchronous Rules.
    [Test]
    public async Task Rules_OnUsd_UseThousandthTick()
    {
        using var scope = await ReadyScopeAsync();
        scope.ServiceProvider.GetRequiredService<VenueCurrencyState>().Set(Currency.Usd);

        Assert.That(Operator(scope).Rules.PriceTick, Is.EqualTo(0.001m));
    }

    private void Stub(string path, string json, string method = "GET") =>
        Host.Wire
            .Given(Request.Create().WithPath(path).UsingMethod(method))
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody(json));

    [Test]
    public async Task Registry_ResolvesEachTmHost_ToTheTmOperator()
    {
        using var scope = await ReadyScopeAsync();
        var registry = scope.ServiceProvider.GetRequiredService<IOperatorRegistry>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.Resolve(new Uri("https://market.csgo.com/item/AK-47"))?.Id, Is.EqualTo(OperatorId.Tm));
            Assert.That(registry.Resolve(new Uri("https://market.dota2.net/item/Dragonclaw"))?.Id, Is.EqualTo(OperatorId.Tm));
            Assert.That(registry.Resolve(new Uri("https://rust.tm/item/Hazmat"))?.Id, Is.EqualTo(OperatorId.Tm));
            Assert.That(registry.Resolve(new Uri("https://tf2.tm/item/Hat"))?.Id, Is.EqualTo(OperatorId.Tm));
            Assert.That(registry.Resolve(new Uri("https://buff.163.com/goods/1")), Is.Null);
        }
    }

    // TM's CDN is keyed by the hash name itself, so a thumbnail needs no prior read of the item - the opposite of Steam,
    // where the icon hash only ever arrives on a description.
    [Test]
    public async Task ImageUrl_ForCs2_TakesTheRequestedWidthAndThePhaseVariant()
    {
        using var scope = await ReadyScopeAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                Operator(scope).ImageUrl(new ItemRef("AK-47 | Redline (Field-Tested)", null, nameof(Game.Cs2)), 128)?.AbsoluteUri,
                Is.EqualTo("https://cdn2.csgo.com/item/image/width=128/AK-47%20%7C%20Redline%20%28Field-Tested%29.webp"));
            Assert.That(
                Operator(scope).ImageUrl(new ItemRef("★ Karambit | Doppler (Factory New)", "phase2", nameof(Game.Cs2)), 128)?.AbsoluteUri,
                Does.Contain("/width=128/phase2/"));
        }
    }

    // Only CS2's CDN takes a width or knows about phases; the other three serve one fixed size.
    [Test]
    public async Task ImageUrl_ForTheOtherGames_IsTheirOwnCdnAtAFixedSize()
    {
        using var scope = await ReadyScopeAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                Operator(scope).ImageUrl(new ItemRef("Dragonclaw Hook", null, nameof(Game.Dota2)), 128)?.AbsoluteUri,
                Is.EqualTo("https://cdn.dota2.net/item/Dragonclaw%20Hook/300.png"));
            Assert.That(
                Operator(scope).ImageUrl(new ItemRef("Hazmat Suit", null, nameof(Game.Rust)), 128)?.AbsoluteUri,
                Is.EqualTo("https://cdn.rust.tm/item/Hazmat%20Suit/300.png"));
        }
    }

    [Test]
    public async Task ImageUrl_WithNoGameReference_IsRefusedRatherThanGuessed()
    {
        using var scope = await ReadyScopeAsync();

        Assert.Throws<DomainException>(() => Operator(scope).ImageUrl(new ItemRef("AK-47 | Redline (Field-Tested)", null, null), 128));
    }

    [Test]
    public async Task Parse_StampsTheGameIntoOperatorRef()
    {
        using var scope = await ReadyScopeAsync();

        var item = Operator(scope).Parse(new Uri("https://market.dota2.net/item/Dragonclaw%20Hook?phase-product=Ruby"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(item.MarketHashName, Is.EqualTo("Dragonclaw Hook"));
            Assert.That(item.Variant, Is.EqualTo("Ruby"));
            Assert.That(item.OperatorRef, Is.EqualTo(nameof(Game.Dota2)));
        }
    }

    [Test]
    public async Task ItemUrl_IsTheLocalisedItemPage()
    {
        using var scope = await ReadyScopeAsync();
        var op = Operator(scope);

        var url = op.ItemUrl(op.Parse(new Uri("https://rust.tm/item/Hazmat%20Suit")));

        Assert.That(url.AbsoluteUri, Is.EqualTo("https://rust.tm/en/Hazmat%20Suit"));
    }

    [Test]
    public async Task GetBookAsync_RoutesToTheGameInOperatorRef()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/bid-ask", """{"bid":[{"price":44.5,"total":2}],"ask":[]}""");
        Stub("/api/v2/search-list-items-by-hash-name-all", """{"success":true,"data":{"AK-47":[{"id":1,"price":"47000"}]}}""");

        var book = await ((IOperatorQuotes)Operator(scope)).GetBookAsync(new ItemRef("AK-47", operatorRef: nameof(Game.Tf2)));

        var query = Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/bid-ask").UsingGet())
            .Single().RequestMessage!.Query!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(query["key"][0], Is.EqualTo("test-key"));
            Assert.That(book.Bids, Is.Not.Empty);
        }
    }

    // The group search showed only each class/instance group's cheapest copy, so a rival's copy above ours in our own group
    // was invisible and the pricer climbed past it, then undercut back, every other pass. Every copy is read instead.
    [Test]
    public async Task GetBookAsync_ReadsEveryCopyOnOffer_NotOneRowPerGroup()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/bid-ask", """{"bid":[],"ask":[]}""");
        Stub("/api/v2/search-list-items-by-hash-name-all", """{"success":true,"data":{"AK-47":[{"id":1,"price":"21"},{"id":2,"price":"22"},{"id":3,"price":"30"}]}}""");

        var book = await ((IOperatorQuotes)Operator(scope)).GetBookAsync(new ItemRef("AK-47", operatorRef: nameof(Game.Cs2)));

        // Encoded brackets, which the live endpoint was measured to accept.
        var url = Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/search-list-items-by-hash-name-all").UsingGet()).Single().RequestMessage!.Url;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(book.Asks, Is.EqualTo([new BookLevel(0.021m, 1), new BookLevel(0.022m, 1), new BookLevel(0.030m, 1)]));
            Assert.That(url, Does.Contain("list_hash_name%5B%5D=AK-47"));
        }
    }

    [Test]
    public async Task GetBookAsync_WithoutAnOperatorRef_Throws()
    {
        using var scope = await ReadyScopeAsync();

        await Assert.ThatAsync(
            () => ((IOperatorQuotes)Operator(scope)).GetBookAsync(new ItemRef("AK-47")),
            Throws.TypeOf<DomainException>());
    }

    [Test]
    public async Task GetInventoryAsync_QueriesOnlyTheGamesInPlay_AndTagsEachCopy()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/my-inventory", """{"success":true,"items":[{"id":"41","market_hash_name":"AK-47","tradable":1}]}""");

        var inventory = await ((IOperatorInventory)Operator(scope)).GetInventoryAsync([new ItemRef("AK-47", operatorRef: nameof(Game.Cs2)), new ItemRef("AK-47", operatorRef: nameof(Game.Rust))]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(inventory.Select(i => i.OperatorRef), Is.EquivalentTo([nameof(Game.Cs2), nameof(Game.Rust)]));
            // Two games in play, so two requests — never one per supported game.
            Assert.That(
                Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/my-inventory").UsingGet()),
                Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task ListAsync_GroupsAssetsByTheirOperatorRef()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/mass-add-to-sale", """{"success":true,"items":[]}""", "POST");

        await ((IOperatorSelling)Operator(scope)).ListAsync(
        [
            new SaleAdd(1, 10m, nameof(Game.Cs2)),
            new SaleAdd(2, 11m, nameof(Game.Cs2)),
            new SaleAdd(3, 12m, nameof(Game.Rust)),
        ]);

        // Two games touched, so two calls — not one per asset.
        Assert.That(
            Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/mass-add-to-sale").UsingPost()),
            Has.Count.EqualTo(2));
    }

    [Test]
    public async Task CheckReadinessAsync_WithoutAKey_IsUnconfiguredAndSaysWhy()
    {
        using var scope = Host.CreateScope();

        var readiness = await Operator(scope).CheckReadinessAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.Configured, Is.False);
            Assert.That(readiness.IsReady, Is.False);
            Assert.That(readiness.Problems.Select(p => p.MessageKey), Is.EqualTo(["operators.tm.noKey"]));
        }
    }

    // The venue must read as fine here. steam_web_api_key is the Steam token the market only receives from ping-new, and
    // ping-new only runs while trading - so before the first start a false flag means "not pinged yet", not a fault. This
    // is the bug that had market.com stuck on Needs attention with nothing the user could do about it.
    [Test]
    public async Task CheckReadinessAsync_WhenOnlyTheSteamTokenIsMissingAndNothingHasPinged_IsReady()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/test", """{"success":true,"status":{"user_token":true,"trade_check":true,"site_notmpban":true,"steam_web_api_key":false}}""");

        var readiness = await Operator(scope).CheckReadinessAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.IsReady, Is.True);
            Assert.That(readiness.Problems, Is.Empty);
        }
    }

    // Once a ping has actually run and failed, the same flag is a real fault and has to say so - with the Steam
    // connection as the remedy, because that is what the market is missing.
    [Test]
    public async Task CheckReadinessAsync_WhenAPingFailedForWantOfASteamSession_SaysToConnectSteam()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/test", """{"success":true,"status":{"user_token":true,"trade_check":true,"site_notmpban":true,"steam_web_api_key":false}}""");
        scope.ServiceProvider.GetRequiredService<PresenceState>().Record(OperatorId.Tm, new PresencePing(PresenceResult.SteamUnavailable));

        var readiness = await Operator(scope).CheckReadinessAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.IsReady, Is.False);
            Assert.That(readiness.Problems.Single().MessageKey, Is.EqualTo("operators.tm.noSteamToken"));
            Assert.That(readiness.Problems.Single().DeepLink, Is.EqualTo("/steam"));
        }
    }

    [Test]
    public async Task CheckReadinessAsync_WhenTheMarketRefusesThePing_QuotesItsReasonAtOnce()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/test", """{"success":true,"status":{"user_token":true,"trade_check":true,"site_notmpban":true,"steam_web_api_key":false}}""");
        scope.ServiceProvider.GetRequiredService<PresenceState>().Record(OperatorId.Tm, new PresencePing(PresenceResult.Rejected, "account banned"));

        var problem = (await Operator(scope).CheckReadinessAsync()).Problems.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(problem.MessageKey, Is.EqualTo("operators.tm.pingRejected"));
            Assert.That(problem.Detail, Is.EqualTo("account banned"));
        }
    }

    // market.csgo blames the trade link on one ping now and then between two that go through; that alone is not a fault.
    [Test]
    public async Task CheckReadinessAsync_WhenOneDoubtfulRefusalFollowsAGoodPing_StaysReady()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/test", """{"success":true,"status":{"user_token":true,"trade_check":true,"site_notmpban":true,"steam_web_api_key":false}}""");
        var presence = scope.ServiceProvider.GetRequiredService<PresenceState>();
        presence.Record(OperatorId.Tm, new PresencePing(PresenceResult.Online));
        presence.Record(OperatorId.Tm, new PresencePing(PresenceResult.Doubtful, "Invalid trade link"));

        Assert.That((await Operator(scope).CheckReadinessAsync()).IsReady, Is.True);
    }

    [Test]
    public async Task CheckReadinessAsync_WhenADoubtfulRefusalRepeats_QuotesItsReason()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/test", """{"success":true,"status":{"user_token":true,"trade_check":true,"site_notmpban":true,"steam_web_api_key":false}}""");
        var presence = scope.ServiceProvider.GetRequiredService<PresenceState>();
        presence.Record(OperatorId.Tm, new PresencePing(PresenceResult.Doubtful, "Invalid trade link"));
        presence.Record(OperatorId.Tm, new PresencePing(PresenceResult.Doubtful, "Invalid trade link"));

        Assert.That((await Operator(scope).CheckReadinessAsync()).Problems.Single().Detail, Is.EqualTo("Invalid trade link"));
    }

    // A successful ping must not leave the flag reading as a fault either: the market can lag a tick behind its own ping.
    [Test]
    public async Task CheckReadinessAsync_WhenTheLastPingWentOnline_IgnoresAStaleSteamTokenFlag()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/test", """{"success":true,"status":{"user_token":true,"trade_check":true,"site_notmpban":true,"steam_web_api_key":false}}""");
        scope.ServiceProvider.GetRequiredService<PresenceState>().Record(OperatorId.Tm, new PresencePing(PresenceResult.Online));

        Assert.That((await Operator(scope).CheckReadinessAsync()).IsReady, Is.True);
    }

    [Test]
    public async Task CheckReadinessAsync_WhenTheMarketReportsProblems_ListsThemAll()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/test", """{"success":true,"status":{"user_token":false,"trade_check":false,"site_notmpban":true,"steam_web_api_key":true}}""");

        var readiness = await Operator(scope).CheckReadinessAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.Configured, Is.True);
            Assert.That(readiness.IsReady, Is.False);
            Assert.That(readiness.Problems.Select(p => p.MessageKey), Does.Contain("operators.tm.noTradeLink"));
            Assert.That(readiness.Problems.Select(p => p.MessageKey), Does.Contain("operators.tm.tradeCheckPending"));
        }
    }

    [Test]
    public async Task CheckReadinessAsync_WhenTheMarketIsAllGood_IsReady()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/test", """{"success":true,"status":{"user_token":true,"trade_check":true,"site_notmpban":true,"steam_web_api_key":true}}""");

        Assert.That((await Operator(scope).CheckReadinessAsync()).IsReady, Is.True);
    }

    [Test]
    public async Task GetBalanceAsync_ReportsAmountAndCurrencyCode()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/get-money", """{"success":true,"money":123.45,"currency":"USD"}""");

        var balance = await ((IOperatorAccount)Operator(scope)).GetBalanceAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(balance.Amount, Is.EqualTo(123.45m));
            Assert.That(balance.CurrencyCode, Is.EqualTo("USD"));
        }
    }

    [Test]
    public async Task GoOnlineAsync_MapsTheMarketResultOntoPresence()
    {
        using var scope = await ReadyScopeAsync();
        await Host.ConnectSteamAsync();
        Stub("/api/v2/ping-new", """{"success":true,"online":true,"p2p":true,"steam_api_key":true}""", "POST");

        Assert.That(await ((IOperatorPresence)Operator(scope)).GoOnlineAsync(), Is.EqualTo(new PresencePing(PresenceResult.Online)));
    }

    [Test]
    public async Task GoOfflineAsync_CallsTheAccountDomainOnce()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/go-offline", """{"success":true}""");

        await ((IOperatorPresence)Operator(scope)).GoOfflineAsync();

        Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/go-offline").UsingGet()), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task BuyAsync_RoutesToTheItemsGame_AndForwardsTheCallersReference()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/buy", """{"success":true,"id":"11868676085"}""");

        var result = await ((IOperatorBuying)Operator(scope)).BuyAsync(new ItemRef("AK-47", operatorRef: nameof(Game.Cs2)), 20m, "ref-7");

        var query = Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/buy").UsingGet()).Single().RequestMessage!.Query!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Success, Is.True);
            Assert.That(query["hash_name"][0], Is.EqualTo("AK-47"));
            // The reconciler looks a purchase up by this, so the adapter must forward it rather than mint its own.
            Assert.That(query["custom_id"][0], Is.EqualTo("ref-7"));
        }
    }

    [Test]
    public async Task GetCheapestAsync_WithoutAVariant_UsesThePlainSearch()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/search-item-by-hash-name", """{"success":true,"data":[{"price":12500}]}""");

        var offer = await ((IOperatorBuying)Operator(scope)).GetCheapestAsync(new ItemRef("AK-47", operatorRef: nameof(Game.Cs2)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offer!.Price, Is.EqualTo(12.5m));
            Assert.That(offer.OfferId, Is.Null);
        }
    }

    [Test]
    public async Task GetCheapestAsync_WithAVariant_UsesTheVariantAwareSearch_AndReturnsAnOfferId()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/search-item-by-hash-name-specific", """{"success":true,"data":[{"id":"listing-42","price":9000}]}""");

        var offer = await ((IOperatorBuying)Operator(scope)).GetCheapestAsync(new ItemRef("Glock", "phase3", nameof(Game.Cs2)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offer!.Price, Is.EqualTo(9m));
            Assert.That(offer.OfferId, Is.EqualTo("listing-42"));
        }
    }

    [Test]
    public async Task PlaceOrderAsync_SendsPriceAndCount()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/set-order", """{"success":true}""");

        await ((IOperatorBidding)Operator(scope)).PlaceOrderAsync(new ItemRef("AK-47", operatorRef: nameof(Game.Cs2)), 15m, 2);

        var query = Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/set-order").UsingGet()).Single().RequestMessage!.Query!;
        Assert.That(query["count"][0], Is.EqualTo("2"));
    }

    [Test]
    public async Task CancelOrderAsync_TargetsTheItem()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/set-order", """{"success":true}""");

        await ((IOperatorBidding)Operator(scope)).CancelOrderAsync(new ItemRef("AK-47", operatorRef: nameof(Game.Cs2)));

        Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/set-order").UsingGet()), Is.Not.Empty);
    }

    [Test]
    public async Task GetActiveOrdersAsync_TagsEachOrderWithItsGame()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/get-orders", """{"success":true,"orders":[{"hash_name":"AWP | Asiimov (Field-Tested)","price":40000}]}""");

        var orders = await ((IOperatorBidding)Operator(scope)).GetActiveOrdersAsync([new ItemRef("AK-47", operatorRef: nameof(Game.Rust))]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(orders.Single().Item.OperatorRef, Is.EqualTo(nameof(Game.Rust)));
            Assert.That(orders.Single().Price, Is.EqualTo(40m));
            Assert.That(
                Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/get-orders").UsingGet()),
                Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task GetFillsAsync_FansOutOverTheGamesInPlay_AndTagsEachFill()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/get-orders-log", """{"success":true,"orders":[{"hash_name":"AK-47","item_id":5,"price":1000,"executed":"1700000000"}]}""");

        var fills = await ((IOperatorBidding)Operator(scope)).GetFillsAsync([new ItemRef("AK-47", operatorRef: nameof(Game.Cs2)), new ItemRef("AK-47", operatorRef: nameof(Game.Rust))]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fills, Has.Count.EqualTo(2));
            Assert.That(fills.Select(f => f.OperatorRef), Is.EquivalentTo([nameof(Game.Cs2), nameof(Game.Rust)]));
        }
    }

    [Test]
    public async Task CancelAllOrdersAsync_SumsWhatEachGameInPlayCleared()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/delete-orders", """{"success":true,"deleted_orders":3}""");

        var cleared = await ((IOperatorBidding)Operator(scope)).CancelAllOrdersAsync(
            [new ItemRef("AK-47", operatorRef: nameof(Game.Cs2)), new ItemRef("AK-47", operatorRef: nameof(Game.Rust))]);

        Assert.That(cleared, Is.EqualTo(6));
    }

    [Test]
    public async Task GetListingsAsync_TagsEachListingWithItsGame()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/items", """{"success":true,"items":[{"item_id":9,"market_hash_name":"AK-47","price":12.5,"status":"1","position":3}]}""");

        var listings = await ((IOperatorSelling)Operator(scope)).GetListingsAsync([new ItemRef("AK-47", operatorRef: nameof(Game.Cs2)), new ItemRef("AK-47", operatorRef: nameof(Game.Rust))]);

        Assert.That(listings.Select(l => l.OperatorRef), Is.EquivalentTo([nameof(Game.Cs2), nameof(Game.Rust)]));
    }

    [Test]
    public async Task RepriceAsync_SendsTheNewPrice()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/mass-set-price-mhn", """{"success":true,"items":[{"success":true,"item_id":1,"price":30}]}""", "POST");

        var accepted = await ((IOperatorSelling)Operator(scope)).RepriceAsync(new ItemRef("AK-47", operatorRef: nameof(Game.Cs2)), 30m);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.True);
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/mass-set-price-mhn").UsingPost()), Has.Count.EqualTo(1));
        }
    }

    // Verbatim from a market.csgo.com reply: the envelope says success and the item inside says it was refused. Reading
    // only the envelope told the caller a price had been set that the market never accepted, and the listing then sat
    // above the whole ladder because nothing ever tried again.
    [Test]
    public async Task RepriceAsync_RateLimitedPerItem_IsARefusalDespiteTheEnvelopeSayingSuccess()
    {
        using var scope = await ReadyScopeAsync();
        Stub(
            "/api/v2/mass-set-price-mhn",
            """{"success":true,"items":[{"success":false,"item_id":11789204396,"price":25,"currency":"USD","error":"too_often"}]}""",
            "POST");

        var accepted = await ((IOperatorSelling)Operator(scope)).RepriceAsync(new ItemRef("AK-47", operatorRef: nameof(Game.Cs2)), 0.025m);

        Assert.That(accepted, Is.False);
    }

    [Test]
    public async Task RemoveAsync_DelistsViaAZeroPrice()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/mass-set-price-mhn", """{"success":true}""", "POST");

        await ((IOperatorSelling)Operator(scope)).RemoveAsync(new ItemRef("AK-47", operatorRef: nameof(Game.Cs2)));

        var body = Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/mass-set-price-mhn").UsingPost())
            .Single().RequestMessage!.Body!;
        Assert.That(body, Does.Contain("\"price\":0"));
    }

    [Test]
    public async Task RemoveAllAsync_ClearsOnlyTheGamesInPlay_AndSumsWhatTheyCleared()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/remove-all-from-sale", """{"success":true,"count":7}""");

        var cleared = await ((IOperatorSelling)Operator(scope)).RemoveAllAsync([new ItemRef("AK-47", operatorRef: nameof(Game.Cs2)), new ItemRef("AK-47", operatorRef: nameof(Game.Rust))]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(cleared, Is.EqualTo(14));
            Assert.That(
                Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/remove-all-from-sale").UsingGet()),
                Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task RefreshInventoryAsync_AsksOnlyTheGamesInPlayToReRead()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/update-inventory", """{"success":true}""");

        await ((IOperatorInventory)Operator(scope)).RefreshInventoryAsync([new ItemRef("AK-47", operatorRef: nameof(Game.Rust))]);

        Assert.That(
            Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/update-inventory").UsingGet()),
            Has.Count.EqualTo(1));
    }

    [Test]
    public async Task RefreshAllInventoryAsync_AsksEveryGameToReRead()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/update-inventory", """{"success":true}""");

        await ((IOperatorInventory)Operator(scope)).RefreshAllInventoryAsync();

        Assert.That(
            Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/update-inventory").UsingGet()),
            Has.Count.EqualTo(4));
    }

    [Test]
    public async Task GetQuotesAsync_GroupsItemsByGame_AndKeysByHashName()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/prices/class_instance/USD.json", """{"AWP | Asiimov (Field-Tested)":{"market_hash_name":"AWP | Asiimov (Field-Tested)","price":55.5,"buy_order":50.0}}""");

        var quotes = await ((IOperatorQuotes)Operator(scope)).GetQuotesAsync(
        [
            new ItemRef("AWP | Asiimov (Field-Tested)", operatorRef: nameof(Game.Cs2)),
            new ItemRef("AWP | Asiimov (Field-Tested)", operatorRef: nameof(Game.Rust)),
        ]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(quotes["AWP | Asiimov (Field-Tested)"].Price, Is.EqualTo(55.5m));
            Assert.That(
                Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/prices/class_instance/USD.json").UsingGet()),
                Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task CheckReadinessAsync_WhenTheMarketCannotBeReached_SaysSo()
    {
        using var scope = await ReadyScopeAsync();
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/test").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(500));

        var readiness = await Operator(scope).CheckReadinessAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.Configured, Is.True);
            Assert.That(readiness.Problems.Select(p => p.MessageKey), Is.EqualTo(["operators.tm.unreachable"]));
        }
    }

    [Test]
    public async Task CheckReadinessAsync_WhenTheMarketRejectsTheKey_PointsAtTheKey()
    {
        using var scope = await ReadyScopeAsync();
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/test").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(401).WithBody("""{"error":"Bad KEY","success":false}"""));

        var readiness = await Operator(scope).CheckReadinessAsync();

        Assert.That(readiness.Problems.Select(p => p.MessageKey), Is.EqualTo(["operators.tm.keyRejected"]));
    }

    // Every flag false and nothing pinged: the Steam-token flag is deliberately absent from this list, because before a
    // ping it says nothing about the account. The other four are all things the user can act on.
    [Test]
    public async Task CheckReadinessAsync_WithEverythingWrong_ReportsEveryProblem()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/test", """{"success":false,"status":null}""");

        var problems = (await Operator(scope).CheckReadinessAsync()).Problems.Select(p => p.MessageKey).ToList();

        Assert.That(problems, Is.EquivalentTo(
        [
            "operators.tm.keyInvalid",
            "operators.tm.noTradeLink",
            "operators.tm.tradeCheckPending",
            "operators.tm.tempBan",
        ]));
    }

    [Test]
    public async Task ItemUrl_CarriesTheVariantAsAPhaseQuery()
    {
        using var scope = await ReadyScopeAsync();

        var url = Operator(scope).ItemUrl(new ItemRef("Doppler", "Phase 2", nameof(Game.Cs2)));

        Assert.That(url.AbsoluteUri, Is.EqualTo("https://market.csgo.com/en/Doppler?phase-product=Phase%202"));
    }

    [Test]
    public async Task ItemUrl_WithAListingId_SelectsThatAsk()
    {
        using var scope = await ReadyScopeAsync();

        var url = Operator(scope).ItemUrl(new ItemRef("Doppler", "Phase 2", nameof(Game.Cs2)), "42");

        Assert.That(url.AbsoluteUri, Is.EqualTo("https://market.csgo.com/en/Doppler?id=42&phase-product=Phase%202"));
    }

    [Test]
    public async Task RefLabel_NamesTheGame_AndIsNullForANonsenseRef()
    {
        using var scope = await ReadyScopeAsync();
        var op = Operator(scope);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(op.RefLabel(nameof(Game.Dota2)), Is.EqualTo("Dota 2"));
            Assert.That(op.RefLabel("Halo"), Is.Null);
        }
    }

    [Test]
    public async Task Parse_OnAHostItDoesNotOwn_Throws()
    {
        using var scope = await ReadyScopeAsync();

        Assert.That(() => Operator(scope).Parse(new Uri("https://buff.163.com/goods/1")), Throws.TypeOf<DomainException>());
    }
}