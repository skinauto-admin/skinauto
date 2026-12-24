using Microsoft.Extensions.Logging;
using Refit;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;
using System.Net;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

internal sealed class TmOperator(ITmClient market, ISecretStore secrets, TmFeed feed, PresenceState presence, VenueCurrencyState currencies, ILogger<TmOperator> logger)
    : IOperator, IOperatorQuotes, IOperatorBuying, IOperatorBidding, IOperatorSelling, IOperatorInventory, IOperatorAccount, IOperatorPresence, IOperatorTrades, IOperatorHandover, IOperatorFeed
{
    // TM serves one account across four game domains, so any of them answers account-level questions.
    private const Game AccountDomain = Game.Cs2;

    private static readonly Game[] AllGames = Enum.GetValues<Game>();

    public OperatorId Id => OperatorId.Tm;

    // The feed itself is a long-lived singleton; the operator is the seam callers discover it through.
    OperatorId IOperatorFeed.Operator => Id;

    public bool IsConnected => feed.IsConnected;

    public Task StartAsync(Func<FeedListing, CancellationToken, Task> onListing, CancellationToken cancellationToken = default) =>
        feed.StartAsync(onListing, cancellationToken);

    public void SetWatched(FeedWatchlist watchlist) => feed.SetWatched(watchlist);

    public Task StopAsync(CancellationToken cancellationToken = default) => feed.StopAsync(cancellationToken);

    // TM's floor is a fixed amount per account currency, not one number: 0.5 on a rouble account and 0.005 on a dollar one,
    // which is the same money either way. A single constant clamped a dollar account a hundredfold too high, refusing prices
    // the market accepts. Currency is known only once a balance has been read, so until then the floor is the venue's own
    // tick and nothing pretends to know better.
    public OperatorRules Rules => new(
        OperatorId.Tm,
        MinListingPrice: MinFor(currencies.Last),
        PriceTick: TickFor(currencies.Last),
        SupportsBuyOrders: true,
        SupportsSnipe: true,
        // TM allows five requests a second across the whole key; a ten-second sweep of the watched set sits far inside it.
        DefaultPollInterval: TimeSpan.FromSeconds(10),
        RequestSpacing: TmHosts.RequestInterval,
        // bid-ask for the bids, search-item-by-hash-name for the asks: neither endpoint has both sides. See GetBookAsync.
        RequestsPerQuote: 2);

    // Only the two values the market states. An unknown currency gets no floor rather than a guessed one: this number
    // clamps real prices, and being wrong about it either blocks good orders or lets refused ones through.
    private static decimal MinFor(Currency? currency) => currency?.Code.ToUpperInvariant() switch
    {
        "RUB" => 0.5m,
        "USD" => 0.005m,
        "EUR" => 0.005m,
        _ => 0.01m,
    };

    // The smallest price step the venue can express, which is the wire unit (TmUnits): USD and EUR are sent in thousandths,
    // so their tick is 0.001, not 0.01 - a coarser tick cannot undercut a 0.126 competitor and rounds it down to 0.12.
    // RUB is sent in hundredths. Unknown currency stays on the safe hundredth until a balance names it.
    private static decimal TickFor(Currency? currency) => currency?.Code.ToUpperInvariant() switch
    {
        "USD" => 0.001m,
        "EUR" => 0.001m,
        _ => 0.01m,
    };

    public bool Owns(Uri itemLink) => GameFromHost(itemLink.Host) is not null;

    public bool OwnsRef(string? operatorRef) =>
        Enum.TryParse<Game>(operatorRef, ignoreCase: true, out var game) && Enum.IsDefined(game);

    public ItemRef Parse(Uri itemLink)
    {
        var game = GameFromHost(itemLink.Host)
            ?? throw new DomainException(new DomainError("That isn't a link to a supported TM market (market.csgo.com, market.dota2.net, rust.tm, tf2.tm).", "link"));

        var (hashName, phase) = TmLink.Parse(itemLink.ToString());
        return new ItemRef(hashName, phase, game.ToString());
    }

    public string? RefLabel(string? operatorRef) =>
        Enum.TryParse<Game>(operatorRef, ignoreCase: true, out var game) && Enum.IsDefined(game) ? game.Label() : null;

    // /en/ is the human item page on the same domain the API answers on. id selects one of the asks listed there.
    public Uri ItemUrl(ItemRef item, string? listingId = null)
    {
        List<string> query = [];
        if (listingId is not null)
        {
            query.Add($"id={Uri.EscapeDataString(listingId)}");
        }

        if (item.Variant is not null)
        {
            query.Add($"phase-product={Uri.EscapeDataString(item.Variant)}");
        }

        var suffix = query.Count == 0 ? "" : $"?{string.Join('&', query)}";
        return new Uri(TmHosts.ApiBaseUrl(GameOf(item)), $"en/{Uri.EscapeDataString(item.MarketHashName)}{suffix}");
    }

    // Only CS2's CDN takes a width or knows about phases; the other three serve one fixed size.
    public Uri ImageUrl(ItemRef item, int width)
    {
        var name = Uri.EscapeDataString(item.MarketHashName);
        var game = GameOf(item);
        var host = TmHosts.ImageHost(game);
        var variant = item.Variant is null ? string.Empty : $"{Uri.EscapeDataString(item.Variant)}/";
        return game == Game.Cs2
            ? new Uri($"https://{host}/item/image/width={width}/{variant}{name}.webp")
            : new Uri($"https://{host}/item/{name}/300.png");
    }

    public async Task<OperatorReadiness> CheckReadinessAsync(CancellationToken cancellationToken = default)
    {
        if (!await secrets.ContainsAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot), cancellationToken))
        {
            return new OperatorReadiness(false, false, [new ReadinessProblem(
                "operators.tm.noKey", "Add your market.csgo.com API key in Settings.", "/operators")]);
        }

        TmReadiness readiness;
        try
        {
            readiness = await market.CheckReadinessAsync(AccountDomain, cancellationToken);
        }
        catch (ApiException e) when (e.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            logger.ReadinessUnreachable(e);
            return new OperatorReadiness(true, true, [new ReadinessProblem(
                "operators.tm.keyRejected", "The market rejected your API key. Check it in Settings.", "/operators")]);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Timeouts and 5xx: the market itself is slow or down, which says nothing about the key - and it clears on
            // its own once a later check gets an answer.
            logger.ReadinessUnreachable(e);
            return new OperatorReadiness(true, true, [new ReadinessProblem(
                "operators.tm.unreachable", "The market isn't responding right now. The app keeps retrying.")]);
        }

        var problems = Problems(readiness, presence.Last(OperatorId.Tm)).ToList();
        if (problems.Count > 0)
        {
            logger.NotReady(string.Join(", ", problems.Select(p => p.MessageKey)));
        }

        return new OperatorReadiness(true, true, [.. problems]);
    }

    public Task<OrderBookSnapshot> GetBookAsync(ItemRef item, CancellationToken cancellationToken = default) =>
        market.GetBookAsync(GameOf(item), item.MarketHashName, item.Variant, cancellationToken);

    public Task<ItemMarketInfo?> GetHistoryAsync(ItemRef item, CancellationToken cancellationToken = default) =>
        market.GetItemInfoAsync(GameOf(item), item.MarketHashName, cancellationToken);

    public async Task<IReadOnlyDictionary<string, Quote>> GetQuotesAsync(IReadOnlyCollection<ItemRef> items, CancellationToken cancellationToken = default)
    {
        var quotes = new Dictionary<string, Quote>(StringComparer.Ordinal);
        foreach (var group in items.GroupBy(GameOf))
        {
            var names = group.Select(i => i.MarketHashName).Distinct(StringComparer.Ordinal).ToList();
            foreach (var (name, quote) in await market.GetMarketQuotesAsync(group.Key, names, cancellationToken))
            {
                quotes[name] = quote;
            }
        }

        return quotes;
    }

    public Task<BuyResult> BuyAsync(ItemRef item, decimal maxPrice, string reference, CancellationToken cancellationToken = default) =>
        market.BuyAsync(GameOf(item), item.MarketHashName, maxPrice, reference, cancellationToken);

    public Task<BuyResult> BuyOfferAsync(ItemRef item, string offerId, decimal price, string reference, CancellationToken cancellationToken = default) =>
        market.BuyByIdAsync(GameOf(item), offerId, price, reference, cancellationToken);

    public async Task<CheapestOffer?> GetCheapestAsync(ItemRef item, CancellationToken cancellationToken = default)
    {
        // Without a variant the plain search is enough and its listing has no addressable id; with one only the
        // variant-aware search can tell the phases apart, and that one does return an id to buy.
        var listing = item.Variant is null
            ? await market.SearchCheapestAsync(GameOf(item), item.MarketHashName, cancellationToken)
            : await market.SearchCheapestSpecificAsync(GameOf(item), item.MarketHashName, item.Variant, cancellationToken);
        return listing is null ? null : new CheapestOffer(listing.Price, listing.Id);
    }

    public Task PlaceOrderAsync(ItemRef item, decimal price, int count, CancellationToken cancellationToken = default) =>
        market.SetOrderAsync(GameOf(item), item.MarketHashName, item.Variant, price, count, cancellationToken);

    public Task CancelOrderAsync(ItemRef item, CancellationToken cancellationToken = default) =>
        market.DeleteOrderAsync(GameOf(item), item.MarketHashName, item.Variant, cancellationToken);

    public async Task<IReadOnlyList<RestingOrder>> GetActiveOrdersAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default)
    {
        var orders = new List<RestingOrder>();
        foreach (var game in GamesIn(inPlay))
        {
            orders.AddRange((await market.GetActiveOrdersAsync(game, cancellationToken))
                .Select(o => new RestingOrder(new ItemRef(o.Key, null, game.ToString()), o.Value)));
        }

        return orders;
    }

    public Task<IReadOnlyList<OrderFill>> GetFillsAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default) =>
        FanOutAsync(GamesIn(inPlay), market.GetOrderFillsAsync, static (fill, game) => fill with { OperatorRef = game.ToString() }, cancellationToken);

    public Task<BuyInfo?> GetPurchaseAsync(ItemRef item, string reference, CancellationToken cancellationToken = default) =>
        market.GetBuyInfoAsync(GameOf(item), reference, cancellationToken);

    public Task<BuyInfo?> GetFillDeliveryAsync(ItemRef item, long itemId, CancellationToken cancellationToken = default) =>
        market.GetFillDeliveryAsync(GameOf(item), itemId, cancellationToken);

    public async Task<int> CancelAllOrdersAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default)
    {
        var cleared = 0;
        foreach (var game in GamesIn(inPlay))
        {
            cleared += await market.DeleteAllOrdersAsync(game, cancellationToken);
        }

        return cleared;
    }

    public Task<IReadOnlyList<SaleListing>> GetListingsAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default) =>
        FanOutAsync(GamesIn(inPlay), market.GetMyListingsAsync, static (listing, game) => listing with { OperatorRef = game.ToString() }, cancellationToken);

    public async Task ListAsync(IReadOnlyList<SaleAdd> items, CancellationToken cancellationToken = default)
    {
        foreach (var group in items.GroupBy(i => GameOfRef(i.OperatorRef)))
        {
            await market.MassListForSaleAsync(group.Key, [.. group], cancellationToken);
        }
    }

    public Task<bool> RepriceAsync(ItemRef item, decimal price, CancellationToken cancellationToken = default) =>
        market.SetSalePriceByHashAsync(GameOf(item), item.MarketHashName, price, cancellationToken);

    // TM has no per-item delist: a zero price is how it retires a listing.
    public Task RemoveAsync(ItemRef item, CancellationToken cancellationToken = default) =>
        market.SetSalePriceByHashAsync(GameOf(item), item.MarketHashName, 0m, cancellationToken);

    public async Task<int> RemoveAllAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default)
    {
        var cleared = 0;
        foreach (var game in GamesIn(inPlay))
        {
            cleared += await market.RemoveAllFromSaleAsync(game, cancellationToken);
        }

        return cleared;
    }

    public Task<IReadOnlyList<InventoryItem>> GetInventoryAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default) =>
        FanOutAsync(GamesIn(inPlay), market.GetInventoryAsync, static (asset, game) => asset with { OperatorRef = game.ToString() }, cancellationToken);

    public async Task RefreshInventoryAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default)
    {
        foreach (var game in GamesIn(inPlay))
        {
            await market.UpdateInventoryAsync(game, cancellationToken);
        }
    }

    // market.com serves a cached mirror of the Steam inventory per game domain, so a picker read has to ask every domain
    // to re-read from Steam rather than only the ones with a resting item.
    public Task RefreshAllInventoryAsync(CancellationToken cancellationToken = default) =>
        Task.WhenAll(AllGames.Select(game => market.UpdateInventoryAsync(game, cancellationToken)));

    public Task<IReadOnlyList<InventoryItem>> GetAllInventoryAsync(CancellationToken cancellationToken = default) =>
        FanOutAsync(AllGames, market.GetInventoryAsync, static (asset, game) => asset with { OperatorRef = game.ToString() }, cancellationToken);

    public async Task<OperatorBalance> GetBalanceAsync(CancellationToken cancellationToken = default)
    {
        var balance = await market.GetBalanceAsync(AccountDomain, cancellationToken);
        // Recorded because Rules is synchronous and its floor depends on this: the venue states its currency here and
        // nowhere else.
        currencies.Set(Currency.FromCode(balance.Currency));
        return new OperatorBalance(balance.Amount, balance.Currency);
    }

    public Task<ulong?> ResolveOwnerSteamIdAsync(string credential, CancellationToken cancellationToken = default) =>
        market.ResolveAccountSteamIdAsync(credential, cancellationToken);

    public Task<PresencePing> GoOnlineAsync(CancellationToken cancellationToken = default) =>
        market.GoOnlineAsync(AccountDomain, cancellationToken);

    public Task GoOfflineAsync(CancellationToken cancellationToken = default) =>
        market.GoOfflineAsync(AccountDomain, cancellationToken);

    // Every game domain keeps its own queue of trades awaiting confirmation, so all of them have to be asked.
    public Task<IReadOnlyList<ExpectedTrade>> GetExpectedTradesAsync(CancellationToken cancellationToken = default) =>
        EveryGameAsync(market.GetExpectedTradesAsync, static (trade, _) => trade, cancellationToken);

    // Per game for the same reason expected trades are: each domain keeps its own delivery queue.
    public Task<IReadOnlyList<PendingHandover>> GetPendingHandoversAsync(CancellationToken cancellationToken = default) =>
        EveryGameAsync(market.GetPendingHandoversAsync, static (h, game) => h with { OperatorRef = game.ToString() }, cancellationToken);

    // Back to the sub-venue that issued the template. Every game is a separate host (TmHosts), so acking a Dota2 delivery on
    // market.csgo.com tells nobody: that venue keeps waiting and the sale expires into a refund plus a penalty.
    public Task AckHandoverAsync(TradeOfferId offer, string? operatorRef, CancellationToken cancellationToken = default) =>
        market.AckHandoverAsync(GameOfRef(operatorRef), offer, cancellationToken);

    private static IEnumerable<ReadinessProblem> Problems(TmReadiness r, PresencePing? presence)
    {
        if (!r.KeyValid)
        {
            yield return new ReadinessProblem("operators.tm.keyInvalid", "Your market key is invalid or unauthorized.", "/operators");
        }

        if (!r.TradeLink)
        {
            yield return new ReadinessProblem(
                "operators.tm.noTradeLink",
                "market.csgo.com is missing your Steam trade link. Copy it from Steam and save it in your market.csgo.com account settings.",
                "https://steamcommunity.com/my/tradeoffers/privacy");
        }

        // steam_web_api_key is not a key the user types anywhere: the market means the Steam token this app reads from the
        // Steam session and hands over with ping-new, and only trading pings. So on its own a false flag says "the bot has
        // not started yet", which is not a fault and must not push the venue to Needs attention. It becomes a problem only
        // once a ping has actually run and failed.
        if (!r.SteamApiKey && presence?.Result is PresenceResult.SteamUnavailable or PresenceResult.Rejected)
        {
            yield return presence.Result == PresenceResult.SteamUnavailable
                ? new ReadinessProblem(
                    "operators.tm.noSteamToken",
                    "market.csgo.com can't see your Steam session. Connect Steam so the app can pass it a Steam token.",
                    "/steam")
                : new ReadinessProblem(
                    "operators.tm.pingRejected",
                    $"market.csgo.com keeps refusing to put your account online: \"{presence.Reason}\".",
                    "/steam",
                    presence.Reason);
        }

        if (!r.TradeCheck)
        {
            yield return new ReadinessProblem("operators.tm.tradeCheckPending", "Your market account hasn't passed the trade check yet.");
        }

        if (!r.NoTempBan)
        {
            yield return new ReadinessProblem("operators.tm.tempBan", "Your market account has a temporary trade ban - resolve it before starting.");
        }
    }

    private static Game? GameFromHost(string host) => AllGames
        .Select(g => (Game: (Game?)g, TmHosts.ApiBaseUrl(g).Host))
        .FirstOrDefault(x => host.Equals(x.Host, StringComparison.OrdinalIgnoreCase)).Game;

    private static Game GameOf(ItemRef item) => GameOfRef(item.OperatorRef);

    private static Game GameOfRef(string? operatorRef) =>
        Enum.TryParse<Game>(operatorRef, ignoreCase: true, out var game) && Enum.IsDefined(game)
            ? game
            : throw new DomainException(new DomainError($"TM item is missing its game reference ('{operatorRef}')."));

    // Only the sub-venues the caller actually has items on: a CS2-only user costs one request per cycle, not four.
    private static Game[] GamesIn(IReadOnlyCollection<ItemRef> inPlay) =>
        [.. inPlay.Select(GameOf).Distinct()];

    private static async Task<IReadOnlyList<TOut>> FanOutAsync<TIn, TOut>(
        IReadOnlyCollection<Game> games,
        Func<Game, CancellationToken, Task<IReadOnlyList<TIn>>> fetch,
        Func<TIn, Game, TOut> tag,
        CancellationToken cancellationToken)
    {
        // Concurrently: the four game domains are separate hosts and the shared rate limiter still spaces the calls,
        // so this trades four stacked round trips (~8s on the sell picker) for one plus the limiter's spacing.
        var perGame = await Task.WhenAll(games.Select(async game =>
            (await fetch(game, cancellationToken)).Select(x => tag(x, game))));

        return [.. perGame.SelectMany(items => items)];
    }

    // Every game host, concurrently, and one that fails is skipped rather than failing the rest. Measured 2026-10-04: tf2.tm and
    // rust.tm hung for 30 s at a time, and asking them in turn - stopping at the first error - left a CS2 user's sales
    // undelivered for that whole pass. The skipped game is retried on the next one.
    private async Task<IReadOnlyList<TOut>> EveryGameAsync<TIn, TOut>(
        Func<Game, CancellationToken, Task<IReadOnlyList<TIn>>> fetch,
        Func<TIn, Game, TOut> tag,
        CancellationToken cancellationToken)
    {
        var perGame = await Task.WhenAll(AllGames.Select(async game =>
        {
            try
            {
                return (await fetch(game, cancellationToken)).Select(x => tag(x, game)).ToList();
            }
            catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.GameUnavailable(game, e);
                return [];
            }
        }));

        return [.. perGame.SelectMany(items => items)];
    }
}