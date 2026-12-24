using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Trading;
using SkinAuto.Client.Infrastructure.Operators.Steam;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Smoke.Tests;

namespace SkinAuto.Client.Smoke.Contracts;

// Every Steam read the client makes, against the live community site and Web API, through the clients the app builds.
// Steam publishes no documentation for the new market's query layer, so this is the only check there is; it retired
// mylistings/myhistory without notice once already. The clients drop rows they cannot key, so the asserts look for data
// where the account is known to have it rather than accepting an empty answer.
// Writes are left out by design - createbuyorder, cancelbuyorder, sellitem, removelisting, buylisting, the trade-offer
// send/cancel/accept and mobileconf ajaxop all act on the account.
[Explicit("Talks to live Steam. Spends nothing, but it needs a restored account.")]
[Category(SmokeCategory.FreeName)]
[Category(SmokeCategory.ContractName)]
[NonParallelizable]
public class SteamContractTests
{
    private const int Cs2 = 730;

    private const string Item = "AK-47 | Redline (Field-Tested)";

    private static SteamMarketClient Market()
    {
        var host = ContractRun.Ready();
        if (host.Get<SteamMarketSession>().TryGetAsync().GetAwaiter().GetResult() is null)
        {
            Assert.Ignore("This backup has no Steam session.");
        }

        return host.Get<SteamMarketClient>();
    }

    [Test]
    public async Task InventoryPageWallet()
    {
        var wallet = await Market().GetWalletAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(wallet, Is.Not.Null);
            Assert.That(wallet?.CurrencyId, Is.GreaterThan(0));
        }
    }

    [Test]
    public async Task OrderBookLoad()
    {
        var book = await Market().GetBookAsync(Cs2, Item);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(book.Asks, Is.Not.Empty);
            Assert.That(book.Bids, Is.Not.Empty);
            Assert.That(book.Asks.Concat(book.Bids), Has.All.Matches<BookLevel>(l => l.Price > 0 && l.Quantity > 0));
        }
    }

    [Test]
    public async Task QueryPriceHistory()
    {
        var history = await Market().GetPriceHistoryAsync(Cs2, Item);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(history?.History, Is.Not.Empty);
            Assert.That(history?.Average, Is.GreaterThan(0m));
        }
    }

    // Steam refuses a throttled listings query with eResult 10 - measured 2026-12-24 after a few runs in a row. That is
    // load, not a broken contract, so it is asked again before it counts.
    [Test]
    public async Task QueryDescriptionAndListingsForItem()
    {
        var market = Market();

        var facts = await market.GetItemFactsAsync(Cs2, Item);
        var cheapest = await CheapestAsync(attemptsLeft: 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(facts.BucketGroupId, Is.Not.Empty);
            Assert.That(facts.IconUrl, Is.Not.Empty);
            Assert.That(cheapest?.Id, Is.Not.Empty);
            Assert.That(cheapest?.Net, Is.GreaterThan(0));
        }

        async Task<SteamListing?> CheapestAsync(int attemptsLeft)
        {
            try
            {
                return await market.GetCheapestListingAsync(facts);
            }
            catch (SteamQueryRefusedException) when (attemptsLeft > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(20));
                return await CheapestAsync(attemptsLeft - 1);
            }
        }
    }

    [Test]
    public async Task Inventory()
    {
        var items = await Market().GetInventoryAsync(Cs2);

        await TestContext.Out.WriteLineAsync($"inventory: {items.Count} items");
        Assert.That(items, Has.All.Matches<InventoryItem>(i => i.AssetId > 0 && i.MarketHashName.Length > 0));
    }

    [Test]
    public async Task QueryMyBuyOrders()
    {
        var orders = await Market().GetBuyOrdersAsync();

        await TestContext.Out.WriteLineAsync($"QueryMyBuyOrders: {orders.Count} orders");
        Assert.That(
            orders,
            Has.All.Matches<BuyOrderRow>(o => !string.IsNullOrEmpty(o.BuyOrderId) && !string.IsNullOrEmpty(o.HashName) && long.Parse(o.Price!) > 0));
    }

    [Test]
    public async Task QueryMyListings()
    {
        var market = Market();

        var listed = await market.GetOwnListingsAsync();
        var pending = await market.GetListingsToConfirmAsync();

        await TestContext.Out.WriteLineAsync($"QueryMyListings: {listed.Count} listed, {pending.Count} awaiting confirmation");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(listed, Has.All.Matches<SteamOwnListing>(l => l.ListingId.Length > 0 && l.Gross > 0));
            Assert.That(pending, Has.All.Matches<OwnListingRow>(l => !string.IsNullOrEmpty(l.ListingId)));
        }
    }

    // The smoke account has bought and sold on Steam, so an empty answer here means the rows stopped reading, not that
    // there is no history.
    [Test]
    public async Task QueryMyHistory()
    {
        var trades = await Market().GetTradesAsync();

        await TestContext.Out.WriteLineAsync($"QueryMyHistory: {trades.Count} trades");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(trades, Is.Not.Empty);
            Assert.That(trades, Has.All.Matches<SteamTrade>(t => t.ItemId > 0 && t.MarketHashName.Length > 0 && t.Gross > 0));
        }
    }

    [Test]
    public async Task MobileConfirmationsList()
    {
        var pending = await ContractRun.Ready().Get<ISteamConfirmations>().FetchPendingAsync();

        await TestContext.Out.WriteLineAsync($"mobileconf getlist: {pending?.Count.ToString() ?? "refused"}");
        Assert.That(pending, Is.Not.Null);
    }

    // Steam's Web API has no "list my offers" read this client uses; the one it does is by id, so an id is borrowed from a
    // market.com trade when the account has one in flight.
    [Test]
    public async Task GetTradeOffer()
    {
        var host = ContractRun.Ready();
        var trades = await host.Get<ITmClient>().GetExpectedTradesAsync(Game.Cs2);
        if (trades.FirstOrDefault(t => t.TradeOfferId is { Length: > 0 }) is not { } trade)
        {
            Assert.Ignore("No market.com trade in flight to read a Steam offer for.");
            return;
        }

        var offer = await host.Get<ISteamTradeOffers>().FindAsync(new TradeOfferId(trade.TradeOfferId!));

        Assert.That(offer?.Partner, Is.Not.Null);
    }
}