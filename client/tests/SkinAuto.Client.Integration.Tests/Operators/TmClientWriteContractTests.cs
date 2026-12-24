using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using WireMock.Matchers;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Operators;

public class TmClientWriteContractTests : IntegrationTest
{
    private async Task<IServiceScope> ReadyScopeAsync()
    {
        await Host.SetMarketKeyAsync("test-key");
        await Host.ConfirmCurrencyAsync(Currency.Usd);
        return Host.CreateScope();
    }

    private static ITmClient Market(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<ITmClient>();

    private void Stub(string path, string json, string method = "GET") =>
        Host.Wire
            .Given(Request.Create().WithPath(path).UsingMethod(method))
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody(json));

    [Test]
    public async Task GetWsToken_ReturnsToken()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/get-ws-token", """{"success":true,"token":"ws-123"}""");

        Assert.That(await Market(scope).GetWsTokenAsync(Game.Cs2), Is.EqualTo("ws-123"));
    }

    [Test]
    public async Task GetWsToken_NullToken_Throws()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/get-ws-token", """{"success":true,"token":null}""");

        await Assert.ThatAsync(() => Market(scope).GetWsTokenAsync(Game.Cs2), Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    public async Task BuyById_SendsAliasedId_WithUnitPrice_AndMapsResult()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/buy", """{"success":true,"id":"11868676087","error":null}""");

        var result = await Market(scope).BuyByIdAsync(Game.Cs2, "listing-55", 20m, "cid-1");

        var query = Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/buy").UsingGet()).Single().RequestMessage!.Query!;
        Assert.That(query["id"][0], Is.EqualTo("listing-55"));
        Assert.That(query["price"][0], Is.EqualTo("20000"));
        Assert.That(query["custom_id"][0], Is.EqualTo("cid-1"));
        Assert.That(result.Success, Is.True);
        Assert.That(result.Id, Is.EqualTo("11868676087"));
    }

    // The live answer of 2026-12-24: id is a number now, not a string. Refusing it turned a purchase that went through into
    // an unconfirmed one.
    [Test]
    public async Task Buy_ReadsTheIdWhenTheMarketSendsItAsANumber()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/buy", """{"success":true,"id":12621818443,"price":"11"}""");

        var result = await Market(scope).BuyAsync(Game.Cs2, "P250 | Sand Dune (Field-Tested)", maxPrice: 0.011m, customId: "cid-2");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.Id, Is.EqualTo("12621818443"));
        }
    }

    [Test]
    public async Task GetBuyInfo_WithData_MapsStageAndPaid()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/get-buy-info-by-custom-id", """{"success":true,"data":{"stage":"2","paid":12.5}}""");

        var info = await Market(scope).GetBuyInfoAsync(Game.Cs2, "cid-1");

        Assert.That(info, Is.Not.Null);
        Assert.That(info!.Stage, Is.EqualTo("2"));
        Assert.That(info.Paid, Is.EqualTo(12.5m));
    }

    // Live shape once a p2p seller has sent, captured 2026-10-03: still stage 1, now naming the seller's Steam offer.
    [Test]
    public async Task GetBuyInfo_SellerHasSent_MapsTheOfferAndTheCopy()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/get-buy-info-by-custom-id", """{"success":true,"data":{"stage":"1","paid":0.03,"trade_id":"9403848240","bot_id":"810469178","receive_until":"1791052287","assetid":"48563057356"}}""");

        var info = await Market(scope).GetBuyInfoAsync(Game.Cs2, "cid-1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(info!.TradeOfferId, Is.EqualTo("9403848240"));
            Assert.That(info.AssetId, Is.EqualTo(48563057356L));
            Assert.That(info.AwaitsAcceptance, Is.True);
        }
    }

    // Live shape of 2026-12-24: stage and the ids turned into numbers. Refusing them left a paid purchase unreceived until
    // the market cancelled it.
    [Test]
    public async Task GetBuyInfo_ReadsTheFieldsWhenTheMarketSendsNumbers()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/get-buy-info-by-custom-id", """{"success":true,"data":{"item_id":12621819345,"stage":1,"paid":0.011,"trade_id":9564576843,"bot_id":1895372995,"receive_until":1798120833,"assetid":53676209669}}""");

        var info = await Market(scope).GetBuyInfoAsync(Game.Cs2, "cid-1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(info!.TradeOfferId, Is.EqualTo("9564576843"));
            Assert.That(info.AssetId, Is.EqualTo(53676209669L));
            Assert.That(info.AwaitsAcceptance, Is.True);
        }
    }

    // Measured live 2026-10-03: before the seller sends, the record says stage 1 with the placeholder trade_id "0".
    [Test]
    public async Task GetBuyInfo_SellerYetToSend_DoesNotAwaitAcceptance()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/get-buy-info-by-custom-id", """{"success":true,"data":{"stage":"1","paid":0.03,"trade_id":"0","assetid":"48563057356"}}""");

        var info = await Market(scope).GetBuyInfoAsync(Game.Cs2, "cid-1");

        Assert.That(info!.AwaitsAcceptance, Is.False);
    }

    [Test]
    public async Task GetBuyInfo_Unsuccessful_ReturnsNull()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/get-buy-info-by-custom-id", """{"success":false,"data":null}""");

        Assert.That(await Market(scope).GetBuyInfoAsync(Game.Cs2, "cid-1"), Is.Null);
    }

    [Test]
    public async Task SearchCheapestSpecific_PicksLowest_ConvertsUnits_AndCarriesId()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/search-item-by-hash-name-specific",
            """{"success":true,"data":[{"id":"a","price":52000},{"id":"b","price":45000}]}""");

        var listing = await Market(scope).SearchCheapestSpecificAsync(Game.Cs2, "Doppler", "Phase 2");

        Assert.That(listing, Is.Not.Null);
        Assert.That(listing!.Price, Is.EqualTo(45m));
        Assert.That(listing.Id, Is.EqualTo("b"));
    }

    [Test]
    public async Task SearchCheapestSpecific_NoPositivePrices_ReturnsNull()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/search-item-by-hash-name-specific", """{"success":true,"data":[{"id":"a","price":0}]}""");

        Assert.That(await Market(scope).SearchCheapestSpecificAsync(Game.Cs2, "Doppler", "Phase 2"), Is.Null);
    }

    [Test]
    public async Task SearchCheapestSpecific_MissingId_ReturnsNull()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/search-item-by-hash-name-specific", """{"success":true,"data":[{"id":"","price":45000}]}""");

        Assert.That(await Market(scope).SearchCheapestSpecificAsync(Game.Cs2, "Doppler", "Phase 2"), Is.Null);
    }

    [Test]
    public async Task SetOrder_SendsAliasedHash_Count_AndUnitPrice()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/set-order", """{"success":true}""");

        await Market(scope).SetOrderAsync(Game.Cs2, "AWP | Asiimov (Field-Tested)", null, 40m, 3);

        var query = Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/set-order").UsingGet()).Single().RequestMessage!.Query!;
        Assert.That(query["market_hash_name"][0], Is.EqualTo("AWP | Asiimov (Field-Tested)"));
        Assert.That(query["count"][0], Is.EqualTo("3"));
        Assert.That(query["price"][0], Is.EqualTo("40000"));
    }

    [Test]
    public async Task DeleteOrder_SendsCountOne_AndZeroPrice()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/set-order", """{"success":true}""");

        await Market(scope).DeleteOrderAsync(Game.Cs2, "AWP | Asiimov (Field-Tested)", null);

        var query = Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/set-order").UsingGet()).Single().RequestMessage!.Query!;
        Assert.That(query["count"][0], Is.EqualTo("1"));
        Assert.That(query["price"][0], Is.EqualTo("0"));
    }

    [Test]
    public async Task DeleteAllOrders_LoopsUntilPartialBatch_AndSumsDeleted()
    {
        using var scope = await ReadyScopeAsync();
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/delete-orders").UsingGet())
            .InScenario("delete")
            .WillSetStateTo("second")
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody("""{"success":true,"deleted_orders":500}"""));
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/delete-orders").UsingGet())
            .InScenario("delete")
            .WhenStateIs("second")
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody("""{"success":true,"deleted_orders":20}"""));

        var total = await Market(scope).DeleteAllOrdersAsync(Game.Cs2);

        Assert.That(total, Is.EqualTo(520));
        Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/delete-orders").UsingGet()), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task DeleteAllOrders_Unsuccessful_ReturnsZero_AndStops()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/delete-orders", """{"success":false,"deleted_orders":0}""");

        var total = await Market(scope).DeleteAllOrdersAsync(Game.Cs2);

        Assert.That(total, Is.EqualTo(0));
        Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/delete-orders").UsingGet()), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task CheckReadiness_MapsStatusFlags()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/test",
            """{"success":true,"status":{"user_token":true,"trade_check":true,"site_notmpban":false,"steam_web_api_key":true}}""");

        var readiness = await Market(scope).CheckReadinessAsync(Game.Cs2);

        Assert.That(readiness.KeyValid, Is.True);
        Assert.That(readiness.TradeLink, Is.True);
        Assert.That(readiness.TradeCheck, Is.True);
        Assert.That(readiness.NoTempBan, Is.False);
        Assert.That(readiness.SteamApiKey, Is.True);
    }

    [Test]
    public async Task CheckReadiness_NullStatus_AllFlagsFalse()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/test", """{"success":false,"status":null}""");

        var readiness = await Market(scope).CheckReadinessAsync(Game.Cs2);

        Assert.That(readiness.KeyValid, Is.False);
        Assert.That(readiness.TradeLink, Is.False);
        Assert.That(readiness.SteamApiKey, Is.False);
    }

    [Test]
    public async Task GoOffline_IssuesRequest()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/go-offline", """{"success":true}""");

        await Market(scope).GoOfflineAsync(Game.Cs2);

        Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/go-offline").UsingGet()), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task UpdateInventory_IssuesRequest()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/update-inventory", """{"success":true}""");

        await Market(scope).UpdateInventoryAsync(Game.Cs2);

        Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/update-inventory").UsingGet()), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task MassListForSale_EmptyList_ReturnsZero_WithoutRequest()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/mass-add-to-sale", """{"success":true,"items":[]}""", "POST");

        var listed = await Market(scope).MassListForSaleAsync(Game.Cs2, []);

        Assert.That(listed, Is.EqualTo(0));
        Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/mass-add-to-sale").UsingPost()), Is.Empty);
    }

    [Test]
    public async Task MassListForSale_ChunksAt50_AndCountsSuccesses()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/mass-add-to-sale",
            """{"success":true,"items":[{"success":true,"asset":1},{"success":false,"asset":2,"error":"nope"}]}""", "POST");

        var items = Enumerable.Range(1, 60).Select(i => new SaleAdd(i, 12m)).ToList();
        var listed = await Market(scope).MassListForSaleAsync(Game.Cs2, items);

        Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/mass-add-to-sale").UsingPost()), Has.Count.EqualTo(2));
        Assert.That(listed, Is.EqualTo(2)); // one success per chunk
    }

    [Test]
    public async Task SetSalePriceByHash_IssuesRequest()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/mass-set-price-mhn", """{"success":true}""", "POST");

        await Market(scope).SetSalePriceByHashAsync(Game.Cs2, "AWP | Asiimov (Field-Tested)", 55m);

        Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/mass-set-price-mhn").UsingPost()), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task RemoveAllFromSale_Success_ReturnsCount()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/remove-all-from-sale", """{"success":true,"count":7}""");

        Assert.That(await Market(scope).RemoveAllFromSaleAsync(Game.Cs2), Is.EqualTo(7));
    }

    [Test]
    public async Task RemoveAllFromSale_Unsuccessful_ReturnsZero()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/remove-all-from-sale", """{"success":false,"count":7}""");

        Assert.That(await Market(scope).RemoveAllFromSaleAsync(Game.Cs2), Is.EqualTo(0));
    }

    [Test]
    public async Task GetMarketQuotes_ItemsWrapper_DedupesToLowerPrice_AndHigherBid()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/prices/class_instance/USD.json",
            """{"items":{"a":{"market_hash_name":"AWP","price":55.5,"buy_order":50.0},"b":{"market_hash_name":"AWP","price":52.0,"buy_order":51.0}}}""");

        var quotes = await Market(scope).GetMarketQuotesAsync(Game.Cs2, ["AWP"]);

        Assert.That(quotes["AWP"].Price, Is.EqualTo(52.0m));
        Assert.That(quotes["AWP"].Bid, Is.EqualTo(51.0m));
    }

    [Test]
    public async Task GetNamesDictionary_ParsesNumericId()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/dictionary/names.json", """{"items":[{"id":628,"hash_name":"AK-47 | Redline (Field-Tested)"}]}""");

        var entries = await Market(scope).GetNamesDictionaryAsync(Game.Cs2);

        Assert.That(entries, Has.Count.EqualTo(1));
        Assert.That(entries[0].NameId, Is.EqualTo(628));
    }

    [Test]
    public async Task GetItemInfo_ParsesStringFormDecimals()
    {
        using var scope = await ReadyScopeAsync();
        const string hash = "AWP | Asiimov (Field-Tested)";
        Stub("/api/v2/get-list-items-info",
            """{"success":true,"data":{"AWP | Asiimov (Field-Tested)":{"min":"40.0","max":"60.0","average":"50.0","history":[]}}}""");

        var info = await Market(scope).GetItemInfoAsync(Game.Cs2, hash);

        Assert.That(info, Is.Not.Null);
        Assert.That(info!.Min, Is.EqualTo(40.0m));
        Assert.That(info.Max, Is.EqualTo(60.0m));
        Assert.That(info.Average, Is.EqualTo(50.0m));
    }

    [Test]
    public async Task GoOnline_NoSteamConnected_ReturnsSteamUnavailable()
    {
        using var scope = await ReadyScopeAsync();

        Assert.That(await Market(scope).GoOnlineAsync(Game.Cs2), Is.EqualTo(new PresencePing(PresenceResult.SteamUnavailable)));
    }

    [Test]
    public async Task GoOnline_PingOnline_ReturnsOnline()
    {
        using var scope = await ReadyScopeAsync();
        await Host.ConnectSteamAsync();
        Stub("/api/v2/ping-new", """{"success":true,"online":true}""", "POST");

        Assert.That(await Market(scope).GoOnlineAsync(Game.Cs2), Is.EqualTo(new PresencePing(PresenceResult.Online)));
    }

    [Test]
    public async Task GoOnline_TooEarlyPing_TreatedAsOnline()
    {
        using var scope = await ReadyScopeAsync();
        await Host.ConnectSteamAsync();
        Stub("/api/v2/ping-new", """{"success":true,"online":false,"message":"too early for ping"}""", "POST");

        Assert.That(await Market(scope).GoOnlineAsync(Game.Cs2), Is.EqualTo(new PresencePing(PresenceResult.Online)));
    }

    [Test]
    public async Task GoOnline_Rejected_ReturnsRejectedWithTheMarketsReason()
    {
        using var scope = await ReadyScopeAsync();
        await Host.ConnectSteamAsync();
        Stub("/api/v2/ping-new", """{"success":true,"online":false,"message":"account banned"}""", "POST");

        Assert.That(await Market(scope).GoOnlineAsync(Game.Cs2), Is.EqualTo(new PresencePing(PresenceResult.Rejected, "account banned")));
    }

    [Test]
    public async Task GoOnline_RefusedOverTheTradeLink_ReturnsDoubtful()
    {
        using var scope = await ReadyScopeAsync();
        await Host.ConnectSteamAsync();
        Stub("/api/v2/ping-new", """{"success":true,"online":false,"message":"check token or mobile authenticator: Неверная ссылка для обмена"}""", "POST");

        Assert.That((await Market(scope).GoOnlineAsync(Game.Cs2)).Result, Is.EqualTo(PresenceResult.Doubtful));
    }

    [Test]
    public async Task GoOnline_PassesTheSessionAccessToken()
    {
        using var scope = await ReadyScopeAsync();
        await Host.ConnectSteamAsync();
        var accessToken = await scope.ServiceProvider.GetRequiredService<ISteamSessionManager>().GetAccessTokenAsync();
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/ping-new").UsingPost())
            .AtPriority(10)
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":true,"online":false,"message":"bad access token"}"""));
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/ping-new").UsingPost().WithBody(new JsonPartialMatcher(new { access_token = accessToken })))
            .AtPriority(1)
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":true,"online":true}"""));

        Assert.That(await Market(scope).GoOnlineAsync(Game.Cs2), Is.EqualTo(new PresencePing(PresenceResult.Online)));
    }
}