using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Smoke.Tests;

namespace SkinAuto.Client.Smoke.Contracts;

// Every market.csgo.com read the client makes, against the live venue, through the Refit interface the app builds. A reply
// our DTOs cannot read throws inside the call; the asserts then pin the fields the client actually acts on, because a
// renamed field deserialises silently to its default and only shows up as a purchase that never confirms.
// Writes are left out by design - buy, set-order, delete-orders, ping-new, go-offline, the sale calls, update-inventory and
// trade-ready all change something on the account.
[Explicit("Talks to the live market. Spends nothing, but it needs a restored account.")]
[Category(SmokeCategory.FreeName)]
[Category(SmokeCategory.ContractName)]
[NonParallelizable]
public class MarketContractTests
{
    // Liquid on every day of the year, so the item reads always have data to assert on.
    private const string Item = "AK-47 | Redline (Field-Tested)";

    private const string PhasedItem = "★ Karambit | Doppler (Factory New)";

    private const string Phase = "phase1";

    private static async Task<(ITmApi Api, string Key)> MarketAsync()
    {
        var host = ContractRun.Ready();
        var key = await host.Get<ISecretStore>().GetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot));
        if (key is not { Length: > 0 })
        {
            Assert.Ignore("This backup has no market.csgo.com key.");
        }

        return (host.Get<TmApiFactory>().For(Game.Cs2), key!);
    }

    private static ITmClient Client() => ContractRun.Ready().Get<ITmClient>();

    [Test]
    public async Task GetMoney()
    {
        var (api, key) = await MarketAsync();

        var reply = await api.GetMoneyAsync(key, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reply.Success, Is.True);
            Assert.That(reply.Money, Is.GreaterThanOrEqualTo(0m));
            Assert.That(reply.Currency, Is.Not.Empty);
        }
    }

    [Test]
    public async Task GetMySteamId()
    {
        var (api, key) = await MarketAsync();

        var reply = await api.GetMySteamIdAsync(key, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reply.Success, Is.True);
            Assert.That(ulong.TryParse(reply.SteamId64, out _), Is.True);
        }
    }

    [Test]
    public async Task GetWsToken()
    {
        var (api, key) = await MarketAsync();

        var reply = await api.GetWsTokenAsync(key, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reply.Success, Is.True);
            Assert.That(reply.Token, Is.Not.Empty);
        }
    }

    [Test]
    public async Task Test()
    {
        var (api, key) = await MarketAsync();

        var reply = await api.TestAsync(key, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reply.Success, Is.True);
            Assert.That(reply.Status, Is.Not.Null);
        }
    }

    [Test]
    public async Task MyInventory()
    {
        var (api, key) = await MarketAsync();

        var reply = await api.GetInventoryAsync(key, CancellationToken.None);

        await TestContext.Out.WriteLineAsync($"my-inventory: {reply.Items?.Count ?? 0} items");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(reply.Success, Is.True);
            Assert.That(reply.Items ?? [], Has.All.Matches<InventoryEntry>(i => long.TryParse(i.Id, out _) && !string.IsNullOrEmpty(i.MarketHashName)));
        }
    }

    [Test]
    public async Task Items()
    {
        var (api, key) = await MarketAsync();

        var reply = await api.GetItemsAsync(key, CancellationToken.None);

        await TestContext.Out.WriteLineAsync($"items: {reply.Items?.Count ?? 0} on sale");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(reply.Success, Is.True);
            Assert.That(reply.Items ?? [], Has.All.Matches<SaleItemEntry>(i => i.ItemId > 0 && !string.IsNullOrEmpty(i.MarketHashName) && i.Price > 0));
        }
    }

    [Test]
    public async Task GetOrders()
    {
        var (api, key) = await MarketAsync();

        var reply = await api.GetOrdersAsync(key, 0, CancellationToken.None);

        await TestContext.Out.WriteLineAsync($"get-orders: success {reply.Success}, {reply.Orders?.Count ?? 0} orders");
        Assert.That(reply.Orders ?? [], Has.All.Matches<OrderItem>(o => !string.IsNullOrEmpty(o.HashName) && o.Price > 0));
    }

    [Test]
    public async Task GetOrdersLog()
    {
        var (api, key) = await MarketAsync();

        var reply = await api.GetOrdersLogAsync(key, 0, CancellationToken.None);

        await TestContext.Out.WriteLineAsync($"get-orders-log: success {reply.Success}, {reply.Orders?.Count ?? 0} fills");
        Assert.That(reply.Orders ?? [], Has.All.Matches<OrderLogItem>(o => o.ItemId > 0 && !string.IsNullOrEmpty(o.HashName) && o.Price > 0));
    }

    [Test]
    public async Task History()
    {
        var (api, key) = await MarketAsync();

        var reply = await api.GetHistoryAsync(key, CancellationToken.None);

        await TestContext.Out.WriteLineAsync($"history: success {reply.Success}, {reply.Data?.Count ?? 0} entries");
        Assert.That(reply.Data ?? [], Has.All.Matches<HistoryEntry>(e => long.TryParse(e.ItemId, out _) && !string.IsNullOrEmpty(e.Stage)));
    }

    [Test]
    public async Task Trades()
    {
        var (api, key) = await MarketAsync();

        var reply = await api.TradesAsync(key, 1, CancellationToken.None);

        await TestContext.Out.WriteLineAsync($"trades: success {reply.Success}, {reply.Trades?.Count ?? 0} trades");
        Assert.That(reply.Trades ?? [], Has.All.Matches<TradeEntry>(t => !string.IsNullOrEmpty(t.TradeId) && !string.IsNullOrEmpty(t.Dir)));
    }

    [Test]
    public async Task TradeRequestGiveP2pAll()
    {
        var (api, key) = await MarketAsync();

        var reply = await api.GiveP2pAllAsync(key, CancellationToken.None);

        await TestContext.Out.WriteLineAsync($"trade-request-give-p2p-all: success {reply.Success}, {reply.Offers?.Count ?? 0} offers, error {reply.Error}");
        Assert.That(
            reply.Offers ?? [],
            Has.All.Matches<GiveP2POffer>(o => o.Partner > 0 && o.Items is { Count: > 0 } items && items.TrueForAll(i => long.TryParse(i.AssetId, out _))));
    }

    // Measured 2026-12-24: unlike the -specific read, this one sends no listing id, so only the price is pinned - the client
    // buys a plain item by hash name, never by id.
    [Test]
    public async Task SearchItemByHashName()
    {
        var (api, key) = await MarketAsync();

        var reply = await api.SearchAsync(key, Item, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reply.Success, Is.True);
            Assert.That(reply.Data, Is.Not.Empty);
            Assert.That(reply.Data ?? [], Has.All.Matches<SearchItem>(i => i.Price > 0 && i.Count > 0));
        }
    }

    [Test]
    public async Task SearchItemByHashNameSpecific()
    {
        var (api, key) = await MarketAsync();

        var reply = await api.SearchSpecificAsync(key, PhasedItem, Phase, CancellationToken.None);

        await TestContext.Out.WriteLineAsync($"search-item-by-hash-name-specific: success {reply.Success}, {reply.Data?.Count ?? 0} groups");
        Assert.That(reply.Data ?? [], Has.All.Matches<SearchItem>(i => !string.IsNullOrEmpty(i.Id) && i.Price > 0));
    }

    [Test]
    public async Task SearchListItemsByHashNameAll()
    {
        var (api, key) = await MarketAsync();

        var reply = await api.SearchOffersAsync(key, Item, CancellationToken.None);

        var offers = reply.Offers().ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(reply.Success, Is.True);
            Assert.That(offers, Is.Not.Empty);
            Assert.That(offers, Has.All.Matches<OfferItem>(o => o.Price > 0));
        }
    }

    [Test]
    public async Task BidAsk()
    {
        var (api, key) = await MarketAsync();

        var reply = await api.BidAskAsync(key, Item, null, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reply.Ask, Is.Not.Empty);
            Assert.That((reply.Ask ?? []).Concat(reply.Bid ?? []), Has.All.Matches<PriceLevel>(l => l.Price > 0 && l.Total > 0));
        }
    }

    // A streamed, hand-read file rather than a DTO, so the client's own parser is the contract.
    [Test]
    public async Task PricesClassInstance()
    {
        var quotes = await Client().GetMarketQuotesAsync(Game.Cs2, [Item]);

        Assert.That(quotes.TryGetValue(Item, out var quote) ? quote.Price : null, Is.GreaterThan(0m));
    }

    [Test]
    public async Task GetListItemsInfo()
    {
        var info = await Client().GetItemInfoAsync(Game.Cs2, Item);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(info?.History, Is.Not.Empty);
            Assert.That(info?.Average, Is.GreaterThan(0m));
        }
    }

    [Test]
    public async Task DictionaryNames()
    {
        var names = await Client().GetNamesDictionaryAsync(Game.Cs2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(names, Has.Count.GreaterThan(1000));
            Assert.That(names, Has.Some.Matches<NameIdEntry>(n => n.MarketHashName == Item && n.NameId > 0));
        }
    }

    // Asked about the account's latest purchase, found through history: the custom id is ours, so nothing else names one.
    [Test]
    public async Task GetBuyInfoByCustomId()
    {
        var (api, key) = await MarketAsync();
        var history = await api.GetHistoryAsync(key, CancellationToken.None);
        if (history.Data?.FirstOrDefault(e => e.CustomId is { Length: > 0 }) is not { } bought)
        {
            Assert.Ignore("No purchase in this account's market.com history to ask about.");
            return;
        }

        var reply = await api.GetBuyInfoAsync(key, bought.CustomId!, CancellationToken.None);

        await TestContext.Out.WriteLineAsync($"get-buy-info-by-custom-id: stage {reply.Data?.Stage}, trade {reply.Data?.TradeId}, paid {reply.Data?.Paid}");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(reply.Success, Is.True);
            Assert.That(reply.Data?.Stage, Is.EqualTo(bought.Stage));
            Assert.That(reply.Data?.MarketHashName, Is.Not.Empty);
            Assert.That(reply.Data?.AssetId, Is.EqualTo(bought.AssetId));
            Assert.That(reply.Data?.Paid, Is.GreaterThan(0m));
        }
    }
}