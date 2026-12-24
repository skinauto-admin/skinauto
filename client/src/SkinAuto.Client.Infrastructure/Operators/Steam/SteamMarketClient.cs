using Microsoft.Extensions.Logging;
using Refit;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Trading;
using System.Globalization;
using System.Net;
using System.Text.Json;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

internal sealed class SteamMarketClient(
    HttpClient httpClient,
    SteamMarketSession session,
    SteamWalletCache wallets,
    ISteamItemFactsStore facts,
    SteamIconCache icons,
    ILogger<SteamMarketClient> logger)
{
    private const int PageSize = 1000;

    // Enough for the largest inventory anyone trades out of, and a hard stop so a Steam bug cannot spin the loop.
    private const int MaxPages = 20;

    private static readonly TimeSpan WalletTtl = TimeSpan.FromSeconds(30);

    // Every sweep reads the same few account queries, so they share one answer each rather than asking per item. Short,
    // because the sweeps write as they go and must see their own effect on the next pass.
    private static readonly TimeSpan AccountTtl = TimeSpan.FromSeconds(5);

    // The only page size the account queries accept.
    private const int QueryPageSize = 50;

    private readonly Dictionary<string, (DateTimeOffset ReadAt, object Rows)> _account = [];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly RefitSettings Settings = new(new SystemTextJsonContentSerializer(JsonOptions));

    private readonly ISteamMarketApi _api = RestService.For<ISteamMarketApi>(httpClient, Settings);

    // Null when Steam is not connected or would not tell us - both are readiness problems, not exceptions.
    public async Task<SteamWallet?> GetWalletAsync(CancellationToken cancellationToken = default)
    {
        if (wallets.IsFresh(WalletTtl))
        {
            return wallets.Last;
        }

        if (await session.TryGetAsync(cancellationToken) is not { } credential)
        {
            return null;
        }

        // The contract above is null-on-failure, and an HTTP failure is a failure like any other: Steam answers this page
        // with a 302 to the login page when it will not accept the cookie, and Refit turns that into a throw. Letting it
        // out reached the user as "check your connection" with nothing logged, which named neither the cause nor the fix.
        string page;
        try
        {
            page = await _api.GetInventoryPageAsync(credential.Cookie, credential.SteamId, cancellationToken);
        }
        catch (ApiException e)
        {
            // Where a redirect points is the whole diagnosis: the login page means Steam would not take the session, and
            // anything else means the page itself moved.
            logger.WalletRequestRejected((int)e.StatusCode, e.Headers?.Location?.ToString() ?? "none", e);
            return wallets.Last;
        }
        catch (HttpRequestException e)
        {
            logger.WalletUnreachable(e);
            return wallets.Last;
        }

        if (SteamWallet.FromInventoryPage(page) is not { } wallet)
        {
            logger.WalletUnreadable();
            return wallets.Last;
        }

        wallets.Set(wallet);
        return wallet;
    }

    public async Task<OrderBookSnapshot> GetBookAsync(int appId, string marketHashName, CancellationToken cancellationToken = default)
    {
        var credential = await RequireSessionAsync(cancellationToken);
        var args = JsonSerializer.Serialize(new object[] { appId, marketHashName });
        var response = await _api.GetOrderBookAsync(credential.Cookie, "Load", args, cancellationToken);
        if (response.Data is not { Success: true, Data: { } book })
        {
            throw new InvalidOperationException($"Steam returned no order book for '{marketHashName}' ({appId}).");
        }

        // Asserted, not trusted: the book answers without a session too, in an edge-derived currency that is not even
        // stable over time. A silent swap would read as a tenfold price move with nothing on screen to say why.
        var wallet = await GetWalletAsync(cancellationToken);
        if (wallet is not null && book.Currency != wallet.CurrencyId)
        {
            throw new InvalidOperationException(
                $"Steam quoted '{marketHashName}' in currency {book.Currency} but the wallet is {wallet.CurrencyId}.");
        }

        return new OrderBookSnapshot(Levels(book.BuyOrders, descending: true), Levels(book.SellOrders, descending: false));
    }

    // Steam's daily medians, which is what fills the Base and Max hints the add-item dialog leaves empty for this venue.
    // Gross, like the book, so no fee conversion happens here.
    public async Task<ItemMarketInfo?> GetPriceHistoryAsync(
        int appId, string marketHashName, CancellationToken cancellationToken = default)
    {
        var credential = await RequireSessionAsync(cancellationToken);
        var args = JsonSerializer.Serialize(new object[] { appId, marketHashName });
        var response = await _api.GetPriceHistoryAsync(credential.Cookie, "QueryPriceHistory", args, cancellationToken);
        if (response.Data?.Prices is not { Count: > 0 } points)
        {
            return null;
        }

        // Asserted, not trusted - the same hazard the order book guards against. Steam states the currency it quoted in, and
        // a wallet in dollars shown medians in hryvnia would read as a price collapse with nothing on screen to say why. A
        // hint is not worth being wrong about, so a mismatch shows nothing instead of throwing at the dialog.
        var wallet = await GetWalletAsync(cancellationToken);
        if (wallet is not null && response.Data.Currency != 0 && response.Data.Currency != wallet.CurrencyId)
        {
            logger.PriceHistoryCurrencyMismatch(marketHashName, response.Data.Currency, wallet.CurrencyId);
            return null;
        }

        // price_median is in MAJOR units of the wallet currency, unlike every other price this venue quotes. Measured by
        // comparing the newest median for AUG | Sweeper (Minimal Wear) - 1.46 to 2.05 - against its live ask of 200 minor,
        // i.e. 2.00: dividing by 100 here turned real prices into 0.01.
        var sales = points
            .Select(p => new ItemSale(DateTimeOffset.FromUnixTimeSeconds(p.Time), decimal.Round(p.PriceMedian, 2)))
            .ToList();

        var prices = sales.Select(s => s.Price).ToList();
        return new ItemMarketInfo(prices.Min(), prices.Max(), prices.Average(), sales);
    }

    // Steam's updated market addresses a grouped page, so this is how a pasted link becomes an item: ask the group what it
    // holds, narrowed by the filters the URL itself carries. One name is an answer; several mean the link does not identify
    // a skin and the caller has to say so rather than pick one.
    public async Task<string?> ResolveGroupAsync(
        int appId, string bucketGroupId, IReadOnlyDictionary<string, string[]> filters,
        CancellationToken cancellationToken = default)
    {
        var credential = await RequireSessionAsync(cancellationToken);
        var args = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["appid"] = appId,
            ["strItemName"] = bucketGroupId,
            ["filters"] = filters,
            ["start"] = 0,
        };

        var response = await _api.GetListingsAsync(
            credential.Cookie, "QueryListingsForItem", JsonSerializer.Serialize(new object[] { args }), cancellationToken);
        if (response.Data?.Result is { } result and not 1)
        {
            throw new SteamQueryRefusedException("QueryListingsForItem", result);
        }

        var names = (response.Data?.Listings ?? [])
            .Select(row => row.Description?.MarketHashName)
            .Where(name => name is { Length: > 0 })
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (names.Count != 1)
        {
            return null;
        }

        // The listings carry the same icon_url a description does, so the preview of a pasted link has a picture from this
        // one call. Only cached, not persisted: a listings row cannot say whether the item is a commodity, and writing a
        // facts row with that guessed would poison the snipe path, which reads the same row.
        if ((response.Data?.Listings ?? []).Select(row => row.Description?.IconUrl).FirstOrDefault(i => i is { Length: > 0 })
            is { Length: > 0 } icon)
        {
            icons.Remember(appId, names[0]!, icon);
        }

        return names[0];
    }

    // Read-only on purpose: the callers that need this run inside the trading pass, which already holds SQLite's single
    // writer for its own logs, and a write here failed both as "database is locked".
    public async Task WarmIconAsync(int appId, string marketHashName, CancellationToken cancellationToken = default)
    {
        if (await facts.FindAsync(appId, marketHashName, cancellationToken) is { IconUrl: { Length: > 0 } icon })
        {
            icons.Remember(appId, marketHashName, icon);
        }
    }

    public async Task<IReadOnlyList<InventoryItem>> GetInventoryAsync(int appId, CancellationToken cancellationToken = default)
    {
        var credential = await RequireSessionAsync(cancellationToken);
        var items = new List<InventoryItem>();
        string? cursor = null;

        for (var page = 0; page < MaxPages; page++)
        {
            var response = await _api.GetInventoryAsync(
                credential.Cookie, credential.SteamId, appId, SteamApps.Context, "english", PageSize, cursor, cancellationToken);

            var names = (response.Descriptions ?? [])
                .Where(d => d.MarketHashName is { Length: > 0 })
                .GroupBy(Key)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

            // The inventory read is the one call that already carries every owned item's icon, so the thumbnail costs
            // nothing extra here; asking per item later would be a request each.
            foreach (var description in names.Values.Where(d => d.IconUrl is { Length: > 0 }))
            {
                icons.Remember(appId, description.MarketHashName!, description.IconUrl!);
            }

            foreach (var asset in response.Assets ?? [])
            {
                if (asset.AssetId is null
                    || !long.TryParse(asset.AssetId, CultureInfo.InvariantCulture, out var assetId)
                    || !names.TryGetValue(Key(asset), out var description))
                {
                    continue;
                }

                items.Add(new InventoryItem(
                    assetId, description.MarketHashName!, description.Tradable == 1, description.Marketable == 1, SteamApps.Ref(appId)));
            }

            if (response.MoreItems != 1 || response.LastAssetId is null)
            {
                break;
            }

            cursor = response.LastAssetId;
        }

        return items;
    }

    public Task<IReadOnlyList<BuyOrderRow>> GetBuyOrdersAsync(CancellationToken cancellationToken = default) =>
        CachedAsync("buyorders", async ct =>
        {
            var rows = await QueryAllAsync((cookie, qp, c) => _api.QueryMyBuyOrdersAsync(cookie, "QueryMyBuyOrders", qp, c), "true", ct);
            return (IReadOnlyList<BuyOrderRow>)[.. rows.Select(e => e.Order).OfType<MyBuyOrder>().Select(o => new BuyOrderRow
            {
                AppId = o.AppId,
                HashName = o.HashName,
                WalletCurrency = o.WalletCurrency,
                Price = o.Price.ToString(CultureInfo.InvariantCulture),
                Quantity = o.Quantity.ToString(CultureInfo.InvariantCulture),
                QuantityRemaining = o.QuantityRemaining.ToString(CultureInfo.InvariantCulture),
                BuyOrderId = o.BuyOrderId,
            })];
        }, cancellationToken);

    // Our own listings: active, plus the ones Steam is holding. A held listing is still up, so a sweep that ignored it
    // would list the same copy twice.
    public async Task<IReadOnlyList<SteamOwnListing>> GetOwnListingsAsync(CancellationToken cancellationToken = default) =>
    [
        .. (await ListingsAsync("active", cancellationToken)).Concat(await ListingsAsync("onhold", cancellationToken))
            .Select(Listed)
            .OfType<SteamOwnListing>(),
    ];

    // The listings awaiting a mobile confirmation, which is the only place the id of a listing we just created appears -
    // sellitem itself answers without one.
    public Task<IReadOnlyList<OwnListingRow>> GetListingsToConfirmAsync(CancellationToken cancellationToken = default)
    {
        ForgetListings();
        return ListingsAsync("pendingconfirmation", cancellationToken);
    }

    // Called after every write, so the next read reflects it rather than the cached answer from before.
    public void ForgetListings()
    {
        lock (_account)
        {
            _account.Clear();
        }
    }

    private Task<IReadOnlyList<OwnListingRow>> ListingsAsync(string category, CancellationToken cancellationToken) =>
        CachedAsync($"listings:{category}", async ct =>
        {
            var options = JsonSerializer.Serialize(new { bGetAllData = true, category });
            var rows = await QueryAllAsync((cookie, qp, c) => _api.QueryMyListingsAsync(cookie, "QueryMyListings", qp, c), options, ct);
            return (IReadOnlyList<OwnListingRow>)[.. rows.Where(e => e.Listing is not null).Select(e => new OwnListingRow
            {
                ListingId = e.Listing!.ListingId,
                Price = e.Listing.Price,
                Fee = e.Listing.Fee,
                Status = e.Listing.Status,
                Asset = e.Listing.Asset is { } asset
                    ? new OwnListingAsset
                    {
                        AppId = asset.AppId,
                        ContextId = asset.ContextId,
                        Id = asset.Id,
                        MarketHashName = asset.MarketHashName ?? e.Description?.MarketHashName,
                    }
                    : null,
            })];
        }, cancellationToken);

    private async Task<T> CachedAsync<T>(string key, Func<CancellationToken, Task<T>> read, CancellationToken cancellationToken)
        where T : class
    {
        lock (_account)
        {
            if (_account.TryGetValue(key, out var hit) && DateTimeOffset.UtcNow - hit.ReadAt < AccountTtl)
            {
                return (T)hit.Rows;
            }
        }

        var rows = await read(cancellationToken);
        lock (_account)
        {
            _account[key] = (DateTimeOffset.UtcNow, rows);
        }

        return rows;
    }

    // Pages through one account query to its stated total. args is the JSON of the arguments after [start, count].
    private async Task<List<T>> QueryAllAsync<T>(
        Func<string, string, CancellationToken, Task<UserQueryEnvelope<T>>> query, string args, CancellationToken cancellationToken)
    {
        var credential = await RequireSessionAsync(cancellationToken);
        var rows = new List<T>();
        for (var page = 0; page < MaxPages; page++)
        {
            var start = page * QueryPageSize;
            var response = await query(credential.Cookie, $"[{start},{QueryPageSize},{args}]", cancellationToken);
            if (response.Data is not { Result: 1 } data)
            {
                throw new InvalidOperationException($"Steam refused the account query (eResult {response.Data?.Result.ToString(CultureInfo.InvariantCulture) ?? "none"}).");
            }

            rows.AddRange(data.Items ?? []);
            if (data.Items is not { Count: > 0 } || rows.Count >= data.Total)
            {
                break;
            }
        }

        return rows;
    }

    // A row with no id or no name is dropped rather than reported half-known: the sweep would key it on an empty hash name
    // and pull a listing it never placed.
    private static SteamOwnListing? Listed(OwnListingRow row)
    {
        if (row.ListingId is not { Length: > 0 } listingId
            || row.Asset is not { } asset
            || !long.TryParse(asset.Id, CultureInfo.InvariantCulture, out var assetId)
            || asset.MarketHashName is not { Length: > 0 } name)
        {
            return null;
        }

        return new SteamOwnListing(listingId, asset.AppId, name, assetId, SteamUnits.ToMajor(row.Gross));
    }

    // Our own purchases, whichever way they were made.
    public async Task<IReadOnlyList<SteamTrade>> GetPurchasesAsync(CancellationToken cancellationToken = default) =>
        [.. (await GetTradesAsync(cancellationToken)).Where(t => t.Bought)];

    // Our own sales. Steam has no "my listings that sold" read at all - a sold listing simply leaves the listings - so this
    // is the only place a sale can be seen, and it is why the sell sweep reports sales from history rather than from a
    // listing status.
    public async Task<IReadOnlyList<SteamTrade>> GetSalesAsync(CancellationToken cancellationToken = default) =>
        [.. (await GetTradesAsync(cancellationToken)).Where(t => !t.Bought)];

    // History is paged newest-first and a fill only has to be seen once - the log dedupes on the item id - so the first page
    // is enough.
    public async Task<IReadOnlyList<SteamTrade>> GetTradesAsync(CancellationToken cancellationToken = default)
    {
        var entries = await CachedAsync("history", async ct =>
        {
            var credential = await RequireSessionAsync(ct);
            var response = await _api.QueryMyHistoryAsync(credential.Cookie, "QueryMyHistory", $"[0,{QueryPageSize}]", ct);
            return response.Data is { Result: 1 } data
                ? (IReadOnlyList<MyHistoryEntry>)(data.Items ?? [])
                : throw new InvalidOperationException("Steam would not return our market history.");
        }, cancellationToken);

        // A sale states only the seller's payout; the domain prices in what the buyer paid, which the wallet's fee rules
        // rebuild. Without a wallet the payout stands, an understatement rather than a guess.
        var fees = entries.Any(e => e.EventType == MyHistoryEntry.Sold) && await GetWalletAsync(cancellationToken) is { } wallet
            ? new SteamFees(wallet)
            : null;
        var trades = new List<SteamTrade>();
        foreach (var entry in entries)
        {
            if (entry.EventType is not (MyHistoryEntry.Sold or MyHistoryEntry.Purchased)
                || entry.Listing?.Asset is not { } asset
                || entry.Purchase is not { } purchase
                || !long.TryParse(asset.NewId is { Length: > 0 } moved ? moved : asset.Id, CultureInfo.InvariantCulture, out var itemId)
                || entry.Description?.MarketHashName is not { Length: > 0 } name)
            {
                continue;
            }

            var bought = entry.EventType == MyHistoryEntry.Purchased;
            var gross = bought
                ? purchase.PaidAmount + purchase.PaidFee
                : fees?.BuyerPays(purchase.ReceivedAmount) ?? purchase.ReceivedAmount;
            trades.Add(new SteamTrade(
                asset.AppId, name, itemId, SteamUnits.ToMajor(gross), DateTimeOffset.FromUnixTimeMilliseconds(entry.TimeEvent), bought));
        }

        return trades;
    }

    // 406 is not a transport failure here: it is how Steam delivers need_confirmation, body and all. Letting Refit throw
    // on it would turn "approve this on your phone" into an unhandled error and lose the confirmation id with it.
    public async Task<CreateBuyOrderResponse> CreateBuyOrderAsync(
        int appId, string marketHashName, long unitPriceMinor, int quantity, string? confirmation, CancellationToken cancellationToken = default)
    {
        var credential = await RequireSessionAsync(cancellationToken);
        var wallet = await GetWalletAsync(cancellationToken)
            ?? throw new InvalidOperationException("Steam did not return a wallet, so a buy order cannot be denominated.");

        // price_total is the whole order, not the unit price. The hash name goes in the market_hash_name field even
        // though Steam's own dialog posts an opaque bucket id there: the book we priced against is the one keyed by the
        // name, and bidding into a bucket's narrower book would be a different market from the one we decided on.
        var form = new Dictionary<string, object>
        {
            ["sessionid"] = credential.SessionId,
            ["currency"] = wallet.CurrencyId,
            ["appid"] = appId,
            ["market_hash_name"] = marketHashName,
            ["price_total"] = unitPriceMinor * quantity,
            // Zero unless the account's region adds sales tax on a trade fee, which nothing we read reports. An account
            // that needs one is refused by Steam, and the refusal reaches the user verbatim.
            ["tradefee_tax"] = 0,
            ["quantity"] = quantity,
            ["confirmation"] = confirmation ?? "0",
            ["billing_state"] = string.Empty,
            ["save_my_address"] = 0,
        };

        try
        {
            return await _api.CreateBuyOrderAsync(credential.Cookie, form, cancellationToken);
        }
        catch (ApiException e) when (e.StatusCode == HttpStatusCode.NotAcceptable && e.Content is { Length: > 0 } body)
        {
            return JsonSerializer.Deserialize<CreateBuyOrderResponse>(body, JsonOptions)
                ?? throw new InvalidOperationException("Steam answered a buy order with an unreadable body.");
        }
    }

    // Everything the snipe path needs to address one copy of an item. Cached permanently: a bucket group id, an item's
    // tags and whether it is a commodity are all properties of the item itself, not of the market.
    public async Task<SteamItemFacts> GetItemFactsAsync(int appId, string marketHashName, CancellationToken cancellationToken = default)
    {
        if (await facts.FindAsync(appId, marketHashName, cancellationToken) is { } known)
        {
            // Restores the thumbnail after a restart: the cache is in-memory, the row is not.
            if (known.IconUrl is { Length: > 0 } stored)
            {
                icons.Remember(appId, marketHashName, stored);
            }

            return known;
        }

        var credential = await RequireSessionAsync(cancellationToken);
        var qp = JsonSerializer.Serialize(new object[] { appId, marketHashName });
        var response = await _api.GetDescriptionAsync(credential.Cookie, "QueryDescription", qp, cancellationToken);
        if (response.Data is not { BucketGroupId: { Length: > 0 } group } description)
        {
            throw new InvalidOperationException($"Steam described '{marketHashName}' ({appId}) without a bucket group id.");
        }

        // The only icon source for an item the user has never owned: the inventory read that normally fills this cache has
        // nothing to say about a watch-list item, which is why Steam buy rows had no thumbnail at all.
        if (description.IconUrl is { Length: > 0 } icon)
        {
            icons.Remember(appId, marketHashName, icon);
        }

        var resolved = new SteamItemFacts
        {
            AppId = appId,
            MarketHashName = marketHashName,
            BucketGroupId = group,
            Filters = SteamItemFacts.Encode((description.Tags ?? [])
                .Where(t => t.Category is { Length: > 0 } && t.InternalName is { Length: > 0 })
                .Select(t => (t.Category!, t.InternalName!))),
            Commodity = description.Commodity,
            IconUrl = description.IconUrl,
        };

        await facts.SaveAsync(resolved, cancellationToken);
        return resolved;
    }

    // The cheapest copy of exactly this item, or null when nobody is selling one. The filters narrow the group - which
    // spans every wear of a skin - and the name check is what makes the answer correct rather than merely narrow.
    public async Task<SteamListing?> GetCheapestListingAsync(
        SteamItemFacts item, CancellationToken cancellationToken = default)
    {
        var credential = await RequireSessionAsync(cancellationToken);
        var filters = item.TagFilters()
            .GroupBy(t => t.Category, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(t => t.Tag).ToArray(), StringComparer.Ordinal);

        var args = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["appid"] = item.AppId,
            ["strItemName"] = item.BucketGroupId,
            ["filters"] = filters,
            ["start"] = 0,
        };

        var response = await _api.GetListingsAsync(
            credential.Cookie, "QueryListingsForItem", JsonSerializer.Serialize(new object[] { args }), cancellationToken);
        if (response.Data?.Result is { } result and not 1)
        {
            throw new SteamQueryRefusedException("QueryListingsForItem", result);
        }

        foreach (var row in response.Data?.Listings ?? [])
        {
            if (row.ListingId is not { Length: > 0 } id
                || !string.Equals(row.Description?.MarketHashName, item.MarketHashName, StringComparison.Ordinal))
            {
                continue;
            }

            // Asserted, not trusted: the ladder is quoted in an edge-derived currency without a session, and a silent
            // swap would read as a tenfold price move with nothing on screen to say why.
            var wallet = await GetWalletAsync(cancellationToken);
            if (wallet is not null && row.Currency != 0 && row.Currency != wallet.CurrencyId)
            {
                throw new InvalidOperationException(
                    $"Steam listed '{item.MarketHashName}' in currency {row.Currency} but the wallet is {wallet.CurrencyId}.");
            }

            return new SteamListing(id, row.NetPerUnit, row.FeePerUnit, row.Mine);
        }

        return null;
    }

    // 200 is the answer: buylisting puts its success flag inside the wallet it returns rather than at the top level, and
    // Steam's own client decides on the status too. 406 carries need_confirmation, exactly as createbuyorder does.
    public async Task<BuyListingResponse> BuyListingAsync(
        SteamListing listing, string? confirmation, CancellationToken cancellationToken = default)
    {
        var credential = await RequireSessionAsync(cancellationToken);
        var wallet = await GetWalletAsync(cancellationToken)
            ?? throw new InvalidOperationException("Steam did not return a wallet, so a purchase cannot be denominated.");

        var form = new Dictionary<string, object>
        {
            ["sessionid"] = credential.SessionId,
            ["currency"] = wallet.CurrencyId,
            ["subtotal"] = listing.Net,
            ["fee"] = listing.Fee,
            ["total"] = listing.Gross,
            ["tradefee_tax"] = 0,
            ["quantity"] = 1,
            ["confirmation"] = confirmation ?? "0",
            ["billing_state"] = string.Empty,
            ["save_my_address"] = 0,
        };

        try
        {
            return await _api.BuyListingAsync(credential.Cookie, listing.Id, form, cancellationToken);
        }
        catch (ApiException e) when (e.StatusCode == HttpStatusCode.NotAcceptable && e.Content is { Length: > 0 } body)
        {
            return JsonSerializer.Deserialize<BuyListingResponse>(body, JsonOptions)
                ?? throw new InvalidOperationException("Steam answered a purchase with an unreadable body.");
        }
        catch (ApiException e)
        {
            // A listing that sold while we were deciding is the normal case when polling, not an incident: the body says
            // which, and the caller reports it as a failed snipe rather than a venue fault.
            logger.ListingRefused(listing.Id, (int)e.StatusCode, Trim(e.Content));
            return new BuyListingResponse { Message = e.Content is { Length: > 0 } ? Trim(e.Content) : $"HTTP {(int)e.StatusCode}" };
        }
    }

    private static string Trim(string? body) =>
        body switch
        {
            null => "none",
            { Length: <= 200 } => body,
            _ => body[..200],
        };

    // price is the seller's NET in minor units - the one place in this venue where the gross the domain prices in has to
    // be converted, and the caller does that conversion because only it knows the fee schedule the wallet states.
    public async Task<SellItemResponse> SellItemAsync(
        int appId, long assetId, long netPriceMinor, CancellationToken cancellationToken = default)
    {
        var credential = await RequireSessionAsync(cancellationToken);
        var form = new Dictionary<string, object>
        {
            ["sessionid"] = credential.SessionId,
            ["appid"] = appId,
            ["contextid"] = SteamApps.Context,
            ["assetid"] = assetId,
            ["amount"] = 1,
            ["price"] = netPriceMinor,
        };

        // Steam answers a listing that needs confirming with 200 and requires_confirmation, not with a status code -
        // measured 2026-09-19, where the buy writes deliver need_confirmation as 406. Do not add a 406 branch back here
        // without a payload that shows one.
        return await _api.SellItemAsync(credential.Cookie, form, cancellationToken);
    }

    // Steam answers this one with a bare body rather than a JSON envelope, so the status is the whole answer.
    public async Task<bool> RemoveListingAsync(string listingId, CancellationToken cancellationToken = default)
    {
        var credential = await RequireSessionAsync(cancellationToken);
        var form = new Dictionary<string, object> { ["sessionid"] = credential.SessionId };
        try
        {
            await _api.RemoveListingAsync(credential.Cookie, listingId, form, cancellationToken);
            return true;
        }
        catch (ApiException e)
        {
            logger.ListingRemovalRejected(listingId, (int)e.StatusCode, Trim(e.Content));
            return false;
        }
        finally
        {
            ForgetListings();
        }
    }

    public async Task<bool> CancelBuyOrderAsync(string buyOrderId, CancellationToken cancellationToken = default)
    {
        var credential = await RequireSessionAsync(cancellationToken);
        var form = new Dictionary<string, object> { ["sessionid"] = credential.SessionId, ["buy_orderid"] = buyOrderId };
        var response = await _api.CancelBuyOrderAsync(credential.Cookie, form, cancellationToken);
        if (response.Success != 1)
        {
            logger.CancelRejected(buyOrderId, response.Error ?? $"success={response.Success}");
        }

        return response.Success == 1;
    }

    private async Task<SteamMarketCredential> RequireSessionAsync(CancellationToken cancellationToken) =>
        await session.TryGetAsync(cancellationToken)
        ?? throw new InvalidOperationException("No Steam session is available; connect Steam before trading on its market.");

    // Steam already sends bids high-first and asks low-first, but the engine's competitor selection depends on it, so
    // the order is imposed here rather than assumed.
    private static IReadOnlyList<BookLevel> Levels(List<long>? compact, bool descending)
    {
        if (compact is null)
        {
            return [];
        }

        var levels = new List<BookLevel>(compact.Count / 2);
        for (var i = 0; i + 1 < compact.Count; i += 2)
        {
            levels.Add(new BookLevel(SteamUnits.ToMajor(compact[i]), (int)compact[i + 1]));
        }

        return descending ? [.. levels.OrderByDescending(l => l.Price)] : [.. levels.OrderBy(l => l.Price)];
    }

    private static string Key(InventoryAsset asset) => $"{asset.ClassId}:{asset.InstanceId}";

    private static string Key(InventoryDescription description) => $"{description.ClassId}:{description.InstanceId}";
}

// One side of one of our own market trades, reduced to what the engine records: the gross the buyer paid, and the id the
// copy carries wherever it landed. Bought separates a fill from a sale, which is the only difference Steam states.
internal sealed record SteamTrade(
    int AppId, string MarketHashName, long ItemId, decimal Gross, DateTimeOffset OccurredAt, bool Bought);

// One of our own listings. Carries the listing id a removal is addressed by and the asset id a relist points at again,
// neither of which survives the port's own SaleListing - so the adapter works off this and maps outwards at the seam.
internal sealed record SteamOwnListing(string ListingId, int AppId, string MarketHashName, long AssetId, decimal Gross);

// One listing, priced the way buylisting wants it: the seller's net and the buyer's fee separately, because the form
// carries both and Steam checks their sum.
internal sealed record SteamListing(string Id, long Net, long Fee, bool Mine)
{
    public long Gross => Net + Fee;
}