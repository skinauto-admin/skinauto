using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using System.Text;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Operators;

public class TmClientContractTests : IntegrationTest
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
    public async Task Buy_SendsAliasedQuery_WithUnitPrice()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/buy", """{"success":true,"id":"11868676085"}""");

        await Market(scope).BuyAsync(Game.Cs2, "AK-47 | Redline (Field-Tested)", maxPrice: 20m, customId: "cid-9");

        var q = Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/buy").UsingGet()).Single().RequestMessage!.Query!;
        Assert.That(q["key"][0], Is.EqualTo("test-key"));
        Assert.That(q["hash_name"][0], Is.EqualTo("AK-47 | Redline (Field-Tested)"));
        Assert.That(q["price"][0], Is.EqualTo("20000")); // 20.00 USD * 1000 units/major
        Assert.That(q["custom_id"][0], Is.EqualTo("cid-9"));
    }

    // Shapes copied from the live responses of 2026-10-04: a buy-order fill is found in history by item_id (custom_id null),
    // and its offer is the trade whose list_item_id names that item - which for a direct buy is the very trade_id buy-info
    // reports (P250 11868676085 -> 9403881823, measured).
    private const string FillHistory = """{"success":true,"data":[{"item_id":"11883820654","market_hash_name":"AUG | Sweeper (Minimal Wear)","time":"1791129266","event":"buy","app":730,"stage":"1","custom_id":null,"paid":"24","currency":"USD","assetid":"53928430251"},{"item_id":"11883669074","market_hash_name":"M4A4 | Aeolian Dark (Field-Tested)","time":"1791127671","event":"buy","stage":"5","custom_id":null,"causer":"buyer","paid":"25","currency":"USD","assetid":"53930018216"}]}""";

    private const string OpenTrades = """{"success":true,"trades":[{"dir":"in","trade_id":"9403176530","bot_id":"769022632","timestamp":1791030041,"list_item_id":{"11867105736":{"id":"11867105736","assetid":"53845621970"}}},{"dir":"out","trade_id":"9405665943","bot_id":"1928733865","timestamp":1791129270,"list_item_id":{"11883820654":{"id":"11883820654","assetid":"53928430251","classid":"7993036051","instanceid":"9044432958"}}}]}""";

    [Test]
    public async Task FillDelivery_PendingFill_NamesTheTradeThatCarriesItAndItsCopy()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/history", FillHistory);
        Stub("/api/v2/trades", OpenTrades);

        var info = await Market(scope).GetFillDeliveryAsync(Game.Cs2, 11883820654L);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(info!.Stage, Is.EqualTo("1"));
            Assert.That(info.TradeOfferId, Is.EqualTo("9405665943"));
            Assert.That(info.AssetId, Is.EqualTo(53928430251L));
            Assert.That(info.AwaitsAcceptance, Is.True);
        }
    }

    [Test]
    public async Task FillDelivery_NoTradeCarriesItYet_AwaitsTheSeller()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/history", FillHistory);
        Stub("/api/v2/trades", """{"success":true,"trades":[]}""");

        var info = await Market(scope).GetFillDeliveryAsync(Game.Cs2, 11883820654L);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(info!.Stage, Is.EqualTo("1"));
            Assert.That(info.AwaitsAcceptance, Is.False);
        }
    }

    [Test]
    public async Task FillDelivery_ClosedFill_IsFinal_WithoutReadingTrades()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/history", FillHistory);

        var info = await Market(scope).GetFillDeliveryAsync(Game.Cs2, 11883669074L);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(info!.Stage, Is.EqualTo("5"));
            Assert.That(info.AwaitsAcceptance, Is.False);
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/trades").UsingGet()), Is.Empty);
        }
    }

    [Test]
    public async Task FillDelivery_FillNotInHistoryYet_IsUnknown()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/history", FillHistory);

        Assert.That(await Market(scope).GetFillDeliveryAsync(Game.Cs2, 1L), Is.Null);
    }

    // Envelope, not a bare array: this was declared as List<TradeEntry> and the stub here agreed with it, so the contract
    // test passed while the live call threw.
    [Test]
    public async Task GetExpectedTrades_ParsesTradeIdBotIdAndDirection()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/trades", """{"success":true,"trades":[{"dir":"in","trade_id":"777","bot_id":"bot1"},{"dir":"out","trade_id":"888","bot_id":"bot2"},{"dir":"in","trade_id":""},{"dir":"in","trade_id":"0"}]}""");

        var trades = await Market(scope).GetExpectedTradesAsync(Game.Cs2);

        Assert.That(trades, Has.Count.EqualTo(2)); // blank and placeholder "0" trade_ids dropped
        Assert.That(trades[0].TradeOfferId, Is.EqualTo("777"));
        Assert.That(trades[0].BotId, Is.EqualTo("bot1"));
        Assert.That(trades[0].Direction, Is.EqualTo(SkinAuto.Client.Application.Sending.TradeDirection.Out));
        Assert.That(trades[1].Direction, Is.EqualTo(SkinAuto.Client.Application.Sending.TradeDirection.In));
        var q = Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/trades").UsingGet()).Single().RequestMessage!.Query!;
        Assert.That(q["extended"][0], Is.EqualTo("1"));
    }

    // The live answers of 2026-12-24, trimmed: trades now sends trade_id and bot_id as numbers while history keeps strings.
    // Both are read through the same delivery path, so one reply of each shape proves the ids survive the switch.
    [Test]
    public async Task FillDelivery_ReadsTheTradeWhenTheMarketSendsNumbers()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/history", """{"success":true,"data":[{"item_id":"12634104574","market_hash_name":"P250 | Sand Dune (Field-Tested)","class":"241581542","instance":"302028390","time":"1798122149","settlement":"1798729200","event":"buy","app":730,"stage":"1","for":null,"custom_id":"608081ad2a4649c98fcac6da1afd955a","source":"STEAM","paid":"11","currency":"USD","assetid":"53711584702"}]}""");
        Stub("/api/v2/trades", """{"success":true,"trades":[{"dir":"out","trade_id":9564617786,"bot_id":1894919460,"timestamp":1798122152,"secret":"28W0","nik":"Leopard","list_item_id":{"12634104574":{"id":"12634104574","assetid":"53711584702","classid":"241581542","instanceid":"302028390"}}}]}""");

        var info = await Market(scope).GetFillDeliveryAsync(Game.Cs2, 12634104574L);
        var trades = await Market(scope).GetExpectedTradesAsync(Game.Cs2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(info?.TradeOfferId, Is.EqualTo("9564617786"));
            Assert.That(info?.AssetId, Is.EqualTo(53711584702L));
            Assert.That(trades.Single().BotId, Is.EqualTo("1894919460"));
        }
    }

    // The live idle reply, verbatim: having nothing to do is reported as an error-shaped object rather than an empty
    // list, and that is the response the bare-array declaration threw on.
    [Test]
    public async Task GetExpectedTrades_WhenNoActiveTrades_ReturnsEmptyWithoutThrowing()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/trades", """{"success":false,"error":"active trades from market not found"}""");

        Assert.That(await Market(scope).GetExpectedTradesAsync(Game.Cs2), Is.Empty);
    }

    // A refused key arrives in the same shape as idle. It has to read as "nothing expected" too, so the confirmation
    // cycle holds trades for review rather than throwing on a 5s poll.
    [Test]
    public async Task GetExpectedTrades_WhenKeyRefused_ReturnsEmpty()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/trades", """{"success":false,"error":"Bad KEY"}""");

        Assert.That(await Market(scope).GetExpectedTradesAsync(Game.Cs2), Is.Empty);
    }

    [Test]
    public async Task GetExpectedTrades_WhenNoKeySet_ReturnsEmptyWithoutCallingMarket()
    {
        using var scope = Host.CreateScope();

        var trades = await Market(scope).GetExpectedTradesAsync(Game.Cs2);

        Assert.That(trades, Is.Empty);
        Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/trades").UsingGet()), Is.Empty);
    }

    [Test]
    public async Task GetBalance_ParsesMoneyAndCurrency()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/get-money", """{"success":true,"money":123.45,"currency":"USD"}""");

        var balance = await Market(scope).GetBalanceAsync(Game.Cs2);

        Assert.That(balance.Amount, Is.EqualTo(123.45m));
        Assert.That(balance.Currency, Is.EqualTo("USD"));
    }

    [Test]
    public async Task SearchCheapest_PicksLowest_AndConvertsUnitsToMajor()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/search-item-by-hash-name", """{"success":true,"data":[{"id":"a","price":52000},{"id":"b","price":45000}]}""");

        var listing = await Market(scope).SearchCheapestAsync(Game.Cs2, "AWP | Asiimov (Field-Tested)");

        Assert.That(listing, Is.Not.Null);
        Assert.That(listing!.Price, Is.EqualTo(45m)); // 45000 units / 1000
    }

    [Test]
    public async Task SearchCheapest_NoResults_ReturnsNull()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/search-item-by-hash-name", """{"success":true,"data":[]}""");

        Assert.That(await Market(scope).SearchCheapestAsync(Game.Cs2, "x"), Is.Null);
    }

    [Test]
    public async Task GetBook_FiltersNonPositive_AndSorts()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/bid-ask", """{"bid":[{"price":44.5,"total":2},{"price":0,"total":9},{"price":45.0,"total":1}],"ask":[{"price":1.0,"total":1}]}""");
        Stub(
            "/api/v2/search-list-items-by-hash-name-all",
            """{"success":true,"data":{"AWP | Asiimov (Field-Tested)":[{"id":1,"price":"47000"},{"id":2,"price":"0"},{"id":3,"price":"46000"}]}}""");

        var book = await Market(scope).GetBookAsync(Game.Cs2, "AWP | Asiimov (Field-Tested)", phase: null);

        Assert.That(book.Bids.Select(b => b.Price), Is.EqualTo([45.0m, 44.5m])); // desc, zero dropped
        // From the offer list, not bid-ask's ask side - which is stubbed with a price the assertion would catch.
        Assert.That(book.Asks.Select(a => a.Price), Is.EqualTo([46.0m, 47.0m])); // asc
    }

    // bid-ask reported one offer at 0.026 while the market held two, so the pricing rule could not tell a seller tied with
    // us from our own listing and held instead of undercutting. Tied copies have to survive as separate levels. Prices
    // come quoted, as the live reply sends them.
    [Test]
    public async Task GetBook_TiedOffers_StaySeparateLevels()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/bid-ask", """{"bid":[],"ask":[]}""");
        Stub(
            "/api/v2/search-list-items-by-hash-name-all",
            """{"success":true,"data":{"AUG | Sweeper (Minimal Wear)":[{"id":1,"price":"26"},{"id":2,"price":"26"},{"id":3,"price":"27"}]}}""");

        var book = await Market(scope).GetBookAsync(Game.Cs2, "AUG | Sweeper (Minimal Wear)", phase: null);

        Assert.That(book.Asks.Select(a => a.Price), Is.EqualTo([0.026m, 0.026m, 0.027m]));
    }

    // A refused offer list and an item nobody is selling are the same empty array, and the pricing rule cannot tell
    // them apart: with no rival it climbs back to base. The bids are a separate endpoint and came back fine, so the
    // refusal is flagged rather than thrown - throwing took the bid ladder down with it and marked the venue unreachable.
    [Test]
    public async Task GetBook_WhenTheOfferListIsRefused_SaysSoWithoutLosingTheBids()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/bid-ask", """{"bid":[{"price":0.02,"total":3}],"ask":[]}""");
        Stub("/api/v2/search-list-items-by-hash-name-all", """{"success":false,"error":"too_often"}""");

        var book = await Market(scope).GetBookAsync(Game.Cs2, "AUG | Sweeper (Minimal Wear)", phase: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(book.AsksKnown, Is.False);
            Assert.That(book.Asks, Is.Empty);
            Assert.That(book.Bids.Select(b => b.Price), Is.EqualTo([0.02m]));
        }
    }

    // Nobody selling is "data":[] rather than an empty object - measured 2026-10-02.
    [Test]
    public async Task GetBook_WhenNobodyIsSelling_IsAnEmptyLadderNotAFailure()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/bid-ask", """{"bid":[],"ask":[]}""");
        Stub("/api/v2/search-list-items-by-hash-name-all", """{"success":true,"data":[]}""");

        var book = await Market(scope).GetBookAsync(Game.Cs2, "AUG | Sweeper (Minimal Wear)", phase: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(book.Asks, Is.Empty);
            Assert.That(book.AsksKnown, Is.True);
        }
    }

    // The per-copy list takes no phase, so a phased item still reads the group search, one copy per group.
    [Test]
    public async Task GetBook_PhasedItem_ReadsTheGroupSearch()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/bid-ask", """{"bid":[],"ask":[]}""");
        Stub("/api/v2/search-item-by-hash-name-specific", """{"success":true,"data":[{"price":52000,"count":4},{"price":51000,"count":1}]}""");

        var book = await Market(scope).GetBookAsync(Game.Cs2, "Karambit | Doppler (Factory New)", phase: "phase2");

        Assert.That(book.Asks, Is.EqualTo([new BookLevel(51m, 1), new BookLevel(52m, 1)]));
    }

    [Test]
    public async Task GetNamesDictionary_ParsesItems()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/dictionary/names.json", """{"items":[{"id":"628","hash_name":"AK-47 | Redline (Field-Tested)"},{"id":"77","hash_name":"Glock"}]}""");

        var entries = await Market(scope).GetNamesDictionaryAsync(Game.Cs2);

        Assert.That(entries.Count, Is.EqualTo(2));
        Assert.That(entries[0].NameId, Is.EqualTo(628));
        Assert.That(entries[0].MarketHashName, Is.EqualTo("AK-47 | Redline (Field-Tested)"));
    }

    [Test]
    public async Task GetMarketQuotes_ParsesPriceAndBuyOrder()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/prices/class_instance/USD.json", """{"AWP | Asiimov (Field-Tested)":{"market_hash_name":"AWP | Asiimov (Field-Tested)","price":55.5,"buy_order":50.0}}""");

        var quotes = await Market(scope).GetMarketQuotesAsync(Game.Cs2, ["AWP | Asiimov (Field-Tested)"]);

        Assert.That(quotes.ContainsKey("AWP | Asiimov (Field-Tested)"), Is.True);
        Assert.That(quotes["AWP | Asiimov (Field-Tested)"].Price, Is.EqualTo(55.5m));
        Assert.That(quotes["AWP | Asiimov (Field-Tested)"].Bid, Is.EqualTo(50.0m));
    }

    [Test]
    public async Task GetMarketQuotes_PayloadExceedsReadBuffer_TargetStillParsed()
    {
        using var scope = await ReadyScopeAsync();
        const string target = "AWP | Asiimov (Field-Tested)";
        // ~220KB body vs the 64KB stream buffer forces several refills, so tokens straddle the carry-over
        // boundary and the wanted target lands only after many buffer resets.
        var body = new StringBuilder("{");
        for (var i = 0; i < 2000; i++)
        {
            body.Append($"\"filler-{i} | Some Long Skin Name (Factory New)\":{{\"market_hash_name\":\"filler-{i} | Some Long Skin Name (Factory New)\",\"price\":{i + 1}.5,\"buy_order\":{i}.0}},");
        }
        body.Append($"\"{target}\":{{\"market_hash_name\":\"{target}\",\"price\":55.5,\"buy_order\":50.0}}}}");
        Stub("/api/v2/prices/class_instance/USD.json", body.ToString());

        var quotes = await Market(scope).GetMarketQuotesAsync(Game.Cs2, [target]);

        Assert.That(quotes.Count, Is.EqualTo(1));
        Assert.That(quotes[target].Price, Is.EqualTo(55.5m));
        Assert.That(quotes[target].Bid, Is.EqualTo(50.0m));
    }

    [Test]
    public async Task GetItemInfo_ParsesNestedHistory()
    {
        using var scope = await ReadyScopeAsync();
        const string hash = "AWP | Asiimov (Field-Tested)";
        Stub("/api/v2/get-list-items-info",
            """{"success":true,"data":{"AWP | Asiimov (Field-Tested)":{"min":40.0,"max":60.0,"average":50.0,"history":[[1700000000,45.5],[1700086400,46.0]]}}}""");

        var info = await Market(scope).GetItemInfoAsync(Game.Cs2, hash);

        Assert.That(info, Is.Not.Null);
        Assert.That(info!.Min, Is.EqualTo(40.0m));
        Assert.That(info.Average, Is.EqualTo(50.0m));
        Assert.That(info.History.Count, Is.EqualTo(2));
        Assert.That(info.History[0].Price, Is.EqualTo(45.5m));
    }

    [Test]
    public async Task GetItemInfo_MissingEntry_ReturnsNull()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/get-list-items-info", """{"success":true,"data":{}}""");

        Assert.That(await Market(scope).GetItemInfoAsync(Game.Cs2, "absent"), Is.Null);
    }

    [Test]
    public async Task GetInventory_MapsTradableAssets()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/my-inventory",
            """{"success":true,"items":[{"id":"111","market_hash_name":"AWP | Asiimov (Field-Tested)","tradable":1},{"id":"222","market_hash_name":"x","tradable":0}]}""");

        var items = await Market(scope).GetInventoryAsync(Game.Cs2);

        Assert.That(items.Count, Is.EqualTo(2));
        Assert.That(items.Single(i => i.AssetId == 111).Tradable, Is.True);
        Assert.That(items.Single(i => i.AssetId == 222).Tradable, Is.False);
    }

    [Test]
    public async Task GetOrderFills_ConvertsUnits_AndParsesExecutedDate()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/get-orders-log",
            """{"success":true,"orders":[{"hash_name":"AWP | Asiimov (Field-Tested)","item_id":9,"price":44000,"executed":"2099-01-02T03:04:05Z"}]}""");

        var fills = await Market(scope).GetOrderFillsAsync(Game.Cs2);

        Assert.That(fills.Count, Is.EqualTo(1));
        Assert.That(fills[0].Price, Is.EqualTo(44m)); // 44000 / 1000
        Assert.That(fills[0].ItemId, Is.EqualTo(9));
        Assert.That(fills[0].ExecutedAt, Is.EqualTo(new DateTimeOffset(2099, 1, 2, 3, 4, 5, TimeSpan.Zero)));
    }

    // The live shape: a bare UTC+3 stamp. history dated this very fill 15:54:26 UTC (2026-10-04).
    [Test]
    public async Task GetOrderFills_ReadsTheBareExecutedTimeAsMarketTime()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/get-orders-log",
            """{"success":true,"orders":[{"hash_name":"AUG | Sweeper (Minimal Wear)","phase":"","item_id":"11883820654","created":"2026-10-04 18:49:37","executed":"2026-10-04 18:54:27","price":24,"currency":"USD"}]}""");

        var fills = await Market(scope).GetOrderFillsAsync(Game.Cs2);

        Assert.That(fills.Single().ExecutedAt, Is.EqualTo(new DateTimeOffset(2026, 10, 4, 15, 54, 27, TimeSpan.Zero)));
    }

    [Test]
    public async Task GetActiveOrders_MapsHashToMajorPrice()
    {
        using var scope = await ReadyScopeAsync();
        Stub("/api/v2/get-orders", """{"success":true,"orders":[{"hash_name":"AWP | Asiimov (Field-Tested)","price":40000}]}""");

        var orders = await Market(scope).GetActiveOrdersAsync(Game.Cs2);

        Assert.That(orders["AWP | Asiimov (Field-Tested)"], Is.EqualTo(40m));
    }
}