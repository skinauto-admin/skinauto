using Microsoft.Extensions.Logging;
using Refit;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using SkinAuto.Client.Infrastructure.Persistence;
using System.Buffers;
using System.Globalization;
using System.Net;
using System.Text.Json;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

// TmConfigStore, not IOperatorConfigStore: the interface has one implementation per venue, so resolving it by type in
// an adapter hands whichever venue registered last. An adapter reads its own venue's table by name or not at all.
internal sealed class TmClient(TmApiFactory factory, ISecretStore secrets, TmConfigStore configs, ISteamTokenProvider steam, ILogger<TmClient> logger) : ITmClient
{
    public async Task<IReadOnlyList<ExpectedTrade>> GetExpectedTradesAsync(Game game, CancellationToken cancellationToken = default)
    {
        // No key → no expected trades. The confirmation engine then holds every pending trade for manual review
        // instead of throwing on the 5s poll (fail-closed: nothing is auto-confirmed without a verified match).
        if (_key is null && !await secrets.ContainsAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot), cancellationToken))
        {
            return [];
        }

        var key = await KeyAsync(cancellationToken);
        var response = await factory.For(game).TradesAsync(key, 1, cancellationToken);
        if (!response.Success)
        {
            logger.NoTradesReported(game, response.Error);
        }

        return [.. (response.Trades ?? [])
            // "0" is the venue's placeholder for a trade whose Steam offer does not exist yet - not an id to act on.
            .Where(t => t.TradeId is { Length: > 0 } and not "0")
            .Select(t => new ExpectedTrade(
                t.TradeId!,
                t.BotId ?? string.Empty,
                // The venue names direction from its own side: "in" hands over an item we sold (it leaves us), "out"
                // withdraws one we bought (it arrives).
                string.Equals(t.Dir, "out", StringComparison.OrdinalIgnoreCase) ? TradeDirection.In : TradeDirection.Out,
                OperatorId.Tm))];
    }

    public async Task<IReadOnlyList<PendingHandover>> GetPendingHandoversAsync(Game game, CancellationToken cancellationToken = default)
    {
        // No key -> nothing to deliver, for the same reason expected trades degrade: the delivery poll runs whether or not
        // this venue is configured, and throwing would warn every cycle about a venue the user never set up.
        if (_key is null && !await secrets.ContainsAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot), cancellationToken))
        {
            return [];
        }

        var key = await KeyAsync(cancellationToken);
        var response = await factory.For(game).GiveP2pAllAsync(key, cancellationToken);
        if (response is not { Success: true, Offers: { } offers })
        {
            // Idle is the resting state here exactly as it is for trades: nothing to hand over answers success=false with
            // a "not found" error, so this is Debug and never a fault.
            logger.NoHandoversReported(game, response?.Error);
            return [];
        }

        var pending = new List<PendingHandover>();
        foreach (var offer in offers)
        {
            if (Draft(offer) is { } draft)
            {
                pending.Add(new PendingHandover(draft));
            }
            else
            {
                logger.HandoverTemplateUnusable(game, offer.Partner);
            }
        }

        return pending;
    }

    public async Task AckHandoverAsync(Game game, TradeOfferId offer, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var response = await factory.For(game).TradeReadyAsync(key, offer.Value, cancellationToken);
        if (response is not { Success: true })
        {
            logger.HandoverAckRejected(game, offer.Value, response?.Error);
        }
    }

    // A template missing the token, the message or a parseable asset cannot be sent: the token addresses the buyer and the
    // message is how the market attributes the delivery, so guessing either would deliver to nobody or for nothing.
    private static TradeOfferDraft? Draft(GiveP2POffer offer)
    {
        if (offer.Partner == 0 || offer.Token is not { Length: > 0 } token || offer.TradeOfferMessage is not { Length: > 0 } message)
        {
            return null;
        }

        // All the assets or none of them: the market groups several of one buyer's purchases into a single template, and
        // dropping just the unreadable one would send a short offer that the ack then reports as a completed handover -
        // the buyer is missing an item and nothing is left saying so.
        var items = new List<TradeOfferAsset>();
        foreach (var item in offer.Items ?? [])
        {
            if (!long.TryParse(item.AssetId, out var asset))
            {
                return null;
            }

            items.Add(new TradeOfferAsset(item.AppId, item.ContextId, asset, item.Amount <= 0 ? 1 : item.Amount));
        }

        return items.Count == 0 ? null : new TradeOfferDraft(SteamAccount.FromEither(offer.Partner), token, message, items);
    }

    public async Task<TmBalance> GetBalanceAsync(Game game, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var response = await factory.For(game).GetMoneyAsync(key, cancellationToken);
        // No fallback code: an unreadable currency has to fail currency detection, not quietly become dollars.
        return new TmBalance(response.Money, response.Currency ?? string.Empty);
    }

    public async Task<ulong?> ResolveAccountSteamIdAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await factory.For(Game.Cs2).GetMySteamIdAsync(key, cancellationToken);
            return response.Success && ulong.TryParse(response.SteamId64, out var steamId) ? steamId : null;
        }
        catch (ApiException e) when (e.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return null;
        }
    }

    public async Task<string> GetWsTokenAsync(Game game, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var response = await factory.For(game).GetWsTokenAsync(key, cancellationToken);
        return response.Token ?? throw new InvalidOperationException("Market did not return a websocket token.");
    }

    public async Task<BuyResult> BuyAsync(Game game, string marketHashName, decimal maxPrice, string customId, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var currency = await CurrencyAsync(cancellationToken);
        var response = await factory.For(game).BuyAsync(key, marketHashName, TmUnits.ToUnits(maxPrice, currency), customId, cancellationToken);
        return new BuyResult(response.Success, response.Id, response.Error);
    }

    public async Task<BuyResult> BuyByIdAsync(Game game, string listingId, decimal price, string customId, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var currency = await CurrencyAsync(cancellationToken);
        var response = await factory.For(game).BuyByIdAsync(key, listingId, TmUnits.ToUnits(price, currency), customId, cancellationToken);
        return new BuyResult(response.Success, response.Id, response.Error);
    }

    public async Task<BuyInfo?> GetBuyInfoAsync(Game game, string customId, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var response = await factory.For(game).GetBuyInfoAsync(key, customId, cancellationToken);
        if (response is not { Success: true, Data: { } data })
        {
            return null;
        }

        return new BuyInfo(data.Stage ?? "", data.Paid, data.TradeId, long.TryParse(data.AssetId, out var asset) ? asset : null);
    }

    public async Task<TmListing?> SearchCheapestAsync(Game game, string marketHashName, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var response = await factory.For(game).SearchAsync(key, marketHashName, cancellationToken);
        if (response is not { Success: true, Data.Count: > 0 })
        {
            return null;
        }

        var cheapestUnits = response.Data.Where(i => i.Price > 0).Select(i => i.Price).DefaultIfEmpty(0).Min();
        if (cheapestUnits <= 0)
        {
            return null;
        }

        var currency = await CurrencyAsync(cancellationToken);
        return new TmListing(marketHashName, TmUnits.FromUnits(cheapestUnits, currency));
    }

    public async Task<TmListing?> SearchCheapestSpecificAsync(Game game, string marketHashName, string phase, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var response = await factory.For(game).SearchSpecificAsync(key, marketHashName, phase, cancellationToken);
        if (response is not { Success: true, Data.Count: > 0 })
        {
            return null;
        }

        var cheapest = response.Data.Where(i => i.Price > 0).OrderBy(i => i.Price).FirstOrDefault();
        if (cheapest is null || string.IsNullOrEmpty(cheapest.Id))
        {
            return null;
        }

        var currency = await CurrencyAsync(cancellationToken);
        return new TmListing(marketHashName, TmUnits.FromUnits(cheapest.Price, currency), cheapest.Id);
    }

    public async Task<IReadOnlyList<NameIdEntry>> GetNamesDictionaryAsync(Game game, CancellationToken cancellationToken = default)
    {
        var raw = await factory.For(game).GetNamesAsync(cancellationToken);
        return ParseNames(raw);
    }

    public async Task<IReadOnlyDictionary<string, Quote>> GetMarketQuotesAsync(Game game, IReadOnlyCollection<string> marketHashNames, CancellationToken cancellationToken = default)
    {
        var wanted = marketHashNames as IReadOnlySet<string> ?? marketHashNames.ToHashSet(StringComparer.Ordinal);
        if (wanted.Count == 0)
        {
            return new Dictionary<string, Quote>();
        }

        var currency = await CurrencyAsync(cancellationToken);
        await using var stream = await factory.For(game).GetClassInstancePricesAsync(currency.Code.ToUpperInvariant(), cancellationToken);
        return await ParseQuotesAsync(stream, wanted, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, decimal>> GetActiveOrdersAsync(Game game, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var currency = await CurrencyAsync(cancellationToken);
        var response = await factory.For(game).GetOrdersAsync(key, 0, cancellationToken);
        if (response is not { Success: true, Orders: { } orders })
        {
            return new Dictionary<string, decimal>();
        }

        var map = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var order in orders.Where(o => !string.IsNullOrEmpty(o.HashName)))
        {
            map[order.HashName!] = TmUnits.FromUnits(order.Price, currency);
        }

        return map;
    }

    public async Task SetOrderAsync(Game game, string marketHashName, string? phase, decimal price, int count, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var currency = await CurrencyAsync(cancellationToken);
        await factory.For(game).SetOrderAsync(key, marketHashName, phase, count, TmUnits.ToUnits(price, currency), cancellationToken);
    }

    public async Task DeleteOrderAsync(Game game, string marketHashName, string? phase, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        await factory.For(game).SetOrderAsync(key, marketHashName, phase, 1, 0, cancellationToken);
    }

    public async Task<int> DeleteAllOrdersAsync(Game game, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var api = factory.For(game);
        var total = 0;
        // The market deletes at most 500 per call; keep going while a full batch comes back. Capped to bound worst case.
        for (var i = 0; i < 20; i++)
        {
            var response = await api.DeleteOrdersAsync(key, cancellationToken);
            if (response is not { Success: true } || response.DeletedOrders <= 0)
            {
                break;
            }

            total += response.DeletedOrders;
            if (response.DeletedOrders < 500)
            {
                break;
            }
        }

        return total;
    }

    public async Task<TmReadiness> CheckReadinessAsync(Game game, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var response = await factory.For(game).TestAsync(key, cancellationToken);
        var status = response.Status;
        return new TmReadiness(
            response.Success,
            status?.UserToken ?? false,
            status?.TradeCheck ?? false,
            status?.SiteNoTempBan ?? false,
            status?.SteamWebApiKey ?? false);
    }

    public async Task<PresencePing> GoOnlineAsync(Game game, CancellationToken cancellationToken = default)
    {
        if (await steam.GetTokenAsync(cancellationToken) is not { } token)
        {
            logger.SteamTokenMissing(game);
            return new PresencePing(PresenceResult.SteamUnavailable);
        }

        var key = await KeyAsync(cancellationToken);
        var response = await factory.For(game).PingNewAsync(key, new PingNewBody { AccessToken = token }, cancellationToken);
        if (response is { Success: true } && response.Online)
        {
            // p2p decides who has to build the Steam trade offer for a sold item, and steamApiKey whether the market can
            // build one at all - so a handover that never happens is unreadable without both.
            logger.OnlinePing(game, response.P2p, response.SteamApiKey);
            return new PresencePing(PresenceResult.Online);
        }

        var reason = response.Message ?? response.Ping ?? "unknown";
        // "too early for ping" means we pinged again inside the cooldown — the account is still online from the
        // previous ping, so it's a benign throttle, not a failure.
        if (reason.Contains("too early", StringComparison.OrdinalIgnoreCase))
        {
            return new PresencePing(PresenceResult.Online);
        }

        logger.OnlinePingRejected(game, reason);
        return new PresencePing(IsFlaky(reason) ? PresenceResult.Doubtful : PresenceResult.Rejected, reason);
    }

    // The market now and then blames the trade link on one ping between two that go through. A link that really is wrong
    // is caught by test's own trade-link check, which reports it at once, so this complaint can wait for a repeat.
    private static bool IsFlaky(string reason) =>
        reason.Contains("ссылка для обмена", StringComparison.OrdinalIgnoreCase)
        || reason.Contains("trade link", StringComparison.OrdinalIgnoreCase);

    public async Task GoOfflineAsync(Game game, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        await factory.For(game).GoOfflineAsync(key, cancellationToken);
    }

    public async Task<IReadOnlyList<OrderFill>> GetOrderFillsAsync(Game game, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var currency = await CurrencyAsync(cancellationToken);
        var response = await factory.For(game).GetOrdersLogAsync(key, 0, cancellationToken);
        if (response is not { Success: true, Orders: { } orders })
        {
            return [];
        }

        return [.. orders
            .Where(o => !string.IsNullOrEmpty(o.HashName))
            .Select(o => new OrderFill(o.HashName!, o.ItemId, TmUnits.FromUnits(o.Price, currency), ParseExecuted(o.Executed)))];
    }

    public async Task<BuyInfo?> GetFillDeliveryAsync(Game game, long itemId, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var api = factory.For(game);
        var history = await api.GetHistoryAsync(key, cancellationToken);
        var id = itemId.ToString(CultureInfo.InvariantCulture);
        if (history.Data?.FirstOrDefault(h => h.ItemId == id && h.Event == "buy") is not { } entry)
        {
            return null;
        }

        decimal? paid = decimal.TryParse(entry.Paid, CultureInfo.InvariantCulture, out var units) ? units : null;
        long? asset = long.TryParse(entry.AssetId, out var assetId) ? assetId : null;
        if (entry.Stage != "1")
        {
            return new BuyInfo(entry.Stage ?? "", paid, AssetId: asset);
        }

        // The seller's offer is the open trade that lists this item: trades?extended=1 names each trade's items, which is
        // what a direct buy's buy-info reads back as trade_id. None yet is the seller still to send - asked again next pass.
        var trades = await api.TradesAsync(key, 1, cancellationToken);
        var trade = trades.Trades?.FirstOrDefault(t => t.Items?.ContainsKey(id) == true)?.TradeId;
        return new BuyInfo(entry.Stage, paid, trade, asset);
    }

    public async Task<ItemMarketInfo?> GetItemInfoAsync(Game game, string marketHashName, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var raw = await factory.For(game).GetListItemsInfoAsync(key, marketHashName, cancellationToken);
        return ParseItemInfo(raw, marketHashName);
    }

    public async Task UpdateInventoryAsync(Game game, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        await factory.For(game).UpdateInventoryAsync(key, "en", cancellationToken);
    }

    public async Task<IReadOnlyList<InventoryItem>> GetInventoryAsync(Game game, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var response = await factory.For(game).GetInventoryAsync(key, cancellationToken);
        if (response is not { Success: true, Items: { } items })
        {
            // An empty list and a refused read look identical to every caller above this one, and the sell picker
            // renders both as "you own nothing here". Only the log can tell them apart.
            logger.InventoryUnavailable(game, response?.Success ?? false);
            return [];
        }

        var result = new List<InventoryItem>();
        var dropped = 0;
        foreach (var item in items)
        {
            if (string.IsNullOrEmpty(item.MarketHashName) || !long.TryParse(item.Id, out var asset))
            {
                // Silently skipping these is how an item the venue's own website lists goes missing from the picker
                // with nothing anywhere to say so.
                dropped++;
                continue;
            }

            result.Add(new InventoryItem(asset, item.MarketHashName!, item.Tradable == 1));
        }

        logger.InventoryFetched(game, items.Count, result.Count, dropped, result.Count(i => !i.Sellable));
        return result;
    }

    public async Task<IReadOnlyList<SaleListing>> GetMyListingsAsync(Game game, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var response = await factory.For(game).GetItemsAsync(key, cancellationToken);
        if (response is not { Success: true, Items: { } items })
        {
            return [];
        }

        // 1 is on sale, 2 sold and waiting for the item, 7 (measured 2026-10-02) delivered and waiting out Steam's trade
        // protection before it settles - it stays here for days. 7 is kept so a sale that finished while selling was off
        // is still recorded; the coordinator claims it only if it watched the copy listed, since the row carries no date.
        var listings = items
            .Where(i => !string.IsNullOrEmpty(i.MarketHashName))
            .Select(i => new SaleListing(
                i.ItemId,
                i.MarketHashName!,
                i.Price,
                int.TryParse(i.Status, out var s) ? s : 0,
                i.Position))
            .Where(l => l.Status is 1 or 2 or 7)
            .ToList();

        // A sale stranded at status 2 is silent everywhere else - no Steam trade offer exists yet, so the confirmation poll
        // has nothing to report either - so say it every cycle.
        if (listings.Where(l => l.Status == 2).Select(l => l.ItemId).ToList() is { Count: > 0 } awaiting)
        {
            logger.HandoverPending(game, awaiting.Count, string.Join(", ", awaiting));
        }

        return listings;
    }

    public async Task<int> MassListForSaleAsync(Game game, IReadOnlyList<SaleAdd> items, CancellationToken cancellationToken = default)
    {
        if (items.Count == 0)
        {
            return 0;
        }

        var key = await KeyAsync(cancellationToken);
        var currency = await CurrencyAsync(cancellationToken);
        var cur = currency.Code.ToUpperInvariant();
        var api = factory.For(game);
        var listed = 0;
        // The mass endpoints accept at most 50 items per call.
        foreach (var chunk in items.Chunk(50))
        {
            var body = new MassAddBody
            {
                Items = [.. chunk.Select(x => new MassAddItem { Asset = x.AssetId, Price = TmUnits.ToUnits(x.Price, currency) })],
            };
            var response = await api.MassAddToSaleAsync(key, cur, body, cancellationToken);
            foreach (var result in response?.Items ?? [])
            {
                if (result.Success)
                {
                    listed++;
                }
                else
                {
                    logger.SaleListRejected(game, result.Asset, result.Error ?? "unknown");
                }
            }
        }

        return listed;
    }

    public async Task<bool> SetSalePriceByHashAsync(Game game, string marketHashName, decimal price, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var currency = await CurrencyAsync(cancellationToken);
        var units = TmUnits.ToUnits(price, currency);
        var cur = currency.Code.ToUpperInvariant();
        var body = new MassSetPriceMhnBody { MarketHashName = marketHashName, Price = units };
        var response = await factory.For(game).MassSetPriceMhnAsync(key, cur, body, cancellationToken);

        // The envelope says success even when every item in it was refused - a reprice inside TM's rate limit comes back
        // as {"success":true,"items":[{"success":false,"error":"too_often"}]}. Reading only the envelope left the bot
        // certain of a price the market had rejected, so it never tried again and sat above the whole book. The add path
        // already reads items[]; this is the same response type and now reads it the same way.
        var refused = (response?.Items ?? []).FirstOrDefault(i => !i.Success);
        var accepted = response is { Success: true } && refused is null;
        logger.SaleRepriced(game, marketHashName, units, cur, accepted, refused?.Error ?? response?.Error);
        return accepted;
    }

    public async Task<int> RemoveAllFromSaleAsync(Game game, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var response = await factory.For(game).RemoveAllFromSaleAsync(key, cancellationToken);
        return response is { Success: true } ? response.Count : 0;
    }

    // Two endpoints because neither has both sides. bid-ask is the only source of the bid ladder, but its ask side is
    // not the real one: measured against the same item at the same moment it reported a single offer at 0.026 where the
    // market was showing two, and prices (0.03, 0.04) that search does not have at all (0.031, 0.037, 0.045). Pricing
    // off it meant the bot could not see a seller tied with it and held instead of undercutting. The ask side comes from
    // the offer search instead (see AskUnitsAsync). Concurrently: they are independent reads and the shared limiter still
    // spaces them.
    public async Task<OrderBookSnapshot> GetBookAsync(Game game, string marketHashName, string? phase, CancellationToken cancellationToken = default)
    {
        var key = await KeyAsync(cancellationToken);
        var api = factory.For(game);
        var bidTask = api.BidAskAsync(key, marketHashName, string.IsNullOrEmpty(phase) ? null : phase, cancellationToken);
        var askTask = AskUnitsAsync(api, key, marketHashName, phase, cancellationToken);
        await Task.WhenAll(bidTask, askTask);

        var currency = await CurrencyAsync(cancellationToken);
        var bids = (bidTask.Result?.Bid ?? [])
            .Where(b => b.Price > 0)
            .OrderByDescending(b => b.Price)
            .Select(b => new BookLevel(b.Price, b.Total))
            .ToList();
        // One level per copy, because two sellers tied at a price have to stay two entries or neither can be told from our
        // own listing.
        var asks = (askTask.Result ?? [])
            .Where(units => units > 0)
            .Order()
            .Select(units => new BookLevel(TmUnits.FromUnits(units, currency), 1))
            .ToList();
        // Flagged rather than thrown. A refused read is not an empty ladder - DecideAsk reads "no rival" as permission
        // to climb back to base, so a rate-limited search would walk a competitively-priced listing to the top of the
        // book and the cooldown would hold it there. Throwing said that too, but it took the bid ladder down with it
        // (bid-ask answered fine) and the sell sweep has no per-item isolation, so one unreadable item marked the whole
        // venue unreachable. Success with an empty list stays legitimate: that is an item nobody is selling.
        return new OrderBookSnapshot(bids, asks, askTask.Result is not null);
    }

    // Each copy's own price, or null when the venue refused the read. search-item-by-hash-name answers one row per
    // class/instance group - its cheapest copy, with a count of every copy in it at any price (measured 2026-10-02: one
    // listing under a "0.026 x207" row made it "0.021 x208") - so the copies above the cheapest in our own group were
    // invisible: the pricer climbed past them, then found one cheapest and undercut back, every other pass. The per-copy
    // list has no phase filter, so a phased item still reads groups, counted one copy each.
    private static async Task<IReadOnlyList<int>?> AskUnitsAsync(ITmApi api, string key, string marketHashName, string? phase, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(phase))
        {
            var offers = await api.SearchOffersAsync(key, marketHashName, cancellationToken);
            return offers is { Success: true } ? [.. offers.Offers().Select(o => o.Price)] : null;
        }

        var groups = await api.SearchSpecificAsync(key, marketHashName, phase, cancellationToken);
        return groups is { Success: true } ? [.. (groups.Data ?? []).Select(g => g.Price)] : null;
    }

    private static ItemMarketInfo? ParseItemInfo(string raw, string marketHashName)
    {
        using var document = JsonDocument.Parse(raw);
        if (document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty(marketHashName, out var entry)
            || entry.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var history = new List<ItemSale>();
        if (entry.TryGetProperty("history", out var historyElement) && historyElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var point in historyElement.EnumerateArray())
            {
                if (point.ValueKind == JsonValueKind.Array && point.GetArrayLength() >= 2
                    && point[0].TryGetInt64(out var unixSeconds)
                    && TryReadDecimalValue(point[1], out var price))
                {
                    history.Add(new ItemSale(DateTimeOffset.FromUnixTimeSeconds(unixSeconds), price));
                }
            }
        }

        return new ItemMarketInfo(ReadOptionalDecimal(entry, "min"), ReadOptionalDecimal(entry, "max"), ReadOptionalDecimal(entry, "average"), history);
    }

    private static decimal? ReadOptionalDecimal(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var element) && TryReadDecimalValue(element, out var value) ? value : null;

    private static bool TryReadDecimalValue(JsonElement element, out decimal value)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Number when element.TryGetDecimal(out value):
                return true;
            case JsonValueKind.String when decimal.TryParse(element.GetString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out value):
                return true;
            default:
                value = 0m;
                return false;
        }
    }

    // market.com's own clock runs at a fixed UTC+3 (no daylight saving), and get-orders-log writes it bare:
    // "2026-10-04 18:54:27" for a fill history dates 15:54:26 UTC. Read as UTC, every fill landed three hours in the future,
    // so a rule added within those hours claimed an old fill as its own and stopped bidding. A stated zone still wins.
    private static readonly TimeSpan MarketClock = TimeSpan.FromHours(3);

    private static DateTimeOffset? ParseExecuted(string? value)
    {
        if (!DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
        {
            return null;
        }

        return parsed.Kind == DateTimeKind.Unspecified
            ? new DateTimeOffset(parsed, MarketClock).ToUniversalTime()
            : new DateTimeOffset(parsed.ToUniversalTime(), TimeSpan.Zero);
    }

    private readonly SemaphoreSlim _credGate = new(1, 1);
    private string? _key;
    private Currency? _currency;

    private async Task<string> KeyAsync(CancellationToken cancellationToken)
    {
        if (_key is { } cached)
        {
            return cached;
        }

        await _credGate.WaitAsync(cancellationToken);
        try
        {
            return _key ??= await secrets.GetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot), cancellationToken)
                ?? throw new InvalidOperationException("Market API key is not set.");
        }
        finally
        {
            _credGate.Release();
        }
    }

    private async Task<Currency> CurrencyAsync(CancellationToken cancellationToken)
    {
        if (_currency is { } cached)
        {
            return cached;
        }

        await _credGate.WaitAsync(cancellationToken);
        try
        {
            // Refused rather than guessed: every priced call names a currency and TM only accepts the account's own.
            return _currency ??= (await configs.FindAsync(cancellationToken))?.Currency
                ?? throw new InvalidOperationException("The market account currency has not been detected yet.");
        }
        finally
        {
            _credGate.Release();
        }
    }

    // names.json returns { "items": [ { "id": "628235", "hash_name": "..." }, ... ] } — id and hash_name are strings.
    private static List<NameIdEntry> ParseNames(string raw)
    {
        using var document = JsonDocument.Parse(raw);
        var root = document.RootElement;
        var entries = new List<NameIdEntry>();

        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return entries;
        }

        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object
                && item.TryGetProperty("hash_name", out var nameElement)
                && nameElement.GetString() is { Length: > 0 } hashName
                && item.TryGetProperty("id", out var idElement)
                && TryReadNameId(idElement, out var nameId))
            {
                entries.Add(new NameIdEntry(nameId, hashName));
            }
        }

        return entries;
    }

    private static bool TryReadNameId(JsonElement element, out long value)
    {
        if (element.ValueKind == JsonValueKind.String && long.TryParse(element.GetString(), out value))
        {
            return true;
        }

        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out value))
        {
            return true;
        }

        value = 0;
        return false;
    }

    // The prices catalog is hundreds of MB, so we stream it through a small reused buffer instead of materialising
    // the whole document. Each item is any JSON object carrying "market_hash_name"; we keep only the wanted ones.
    private static async Task<Dictionary<string, Quote>> ParseQuotesAsync(Stream raw, IReadOnlySet<string> wanted, CancellationToken cancellationToken)
    {
        var quotes = new Dictionary<string, Quote>(StringComparer.Ordinal);
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        var open = new Stack<PendingQuote>();
        var pool = new Stack<PendingQuote>();
        var state = new JsonReaderState();
        string? property = null;
        var carried = 0;
        try
        {
            while (true)
            {
                var read = await raw.ReadAsync(buffer.AsMemory(carried), cancellationToken);
                var available = carried + read;
                var isFinal = read == 0;
                var reader = new Utf8JsonReader(buffer.AsSpan(0, available), isFinal, state);
                while (reader.Read())
                {
                    switch (reader.TokenType)
                    {
                        case JsonTokenType.StartObject:
                            var pending = pool.Count > 0 ? pool.Pop() : new PendingQuote();
                            pending.Reset();
                            open.Push(pending);
                            property = null;
                            break;
                        case JsonTokenType.EndObject:
                            if (open.Count > 0)
                            {
                                var item = open.Pop();
                                if (item.Hash is { Length: > 0 } hash && wanted.Contains(hash))
                                {
                                    var existing = quotes.TryGetValue(hash, out var current) ? current : new Quote(null, null);
                                    quotes[hash] = new Quote(Lower(existing.Price, item.Price), Higher(existing.Bid, item.Bid));
                                }
                                pool.Push(item);
                            }
                            property = null;
                            break;
                        case JsonTokenType.PropertyName:
                            property = reader.GetString();
                            break;
                        case JsonTokenType.String when open.Count > 0 && property is { } p:
                            if (p == "market_hash_name")
                            {
                                open.Peek().Hash = reader.GetString();
                            }
                            else if ((p == "price" || p == "buy_order")
                                && decimal.TryParse(reader.GetString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0)
                            {
                                if (p == "price") open.Peek().Price = s; else open.Peek().Bid = s;
                            }
                            property = null;
                            break;
                        case JsonTokenType.Number when open.Count > 0 && property is { } n && reader.TryGetDecimal(out var d) && d > 0:
                            if (n == "price") open.Peek().Price = d; else if (n == "buy_order") open.Peek().Bid = d;
                            property = null;
                            break;
                        default:
                            property = null;
                            break;
                    }
                }
                if (isFinal)
                {
                    break;
                }

                state = reader.CurrentState;
                var consumed = (int)reader.BytesConsumed;
                carried = available - consumed;
                if (carried > 0)
                {
                    Buffer.BlockCopy(buffer, consumed, buffer, 0, carried);
                }

                if (consumed == 0 && carried == buffer.Length)
                {
                    var bigger = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                    Buffer.BlockCopy(buffer, 0, bigger, 0, carried);
                    ArrayPool<byte>.Shared.Return(buffer);
                    buffer = bigger;
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return quotes;
    }

    private sealed class PendingQuote
    {
        public string? Hash;
        public decimal? Price;
        public decimal? Bid;

        public void Reset()
        {
            Hash = null;
            Price = null;
            Bid = null;
        }
    }

    private static decimal? Lower(decimal? a, decimal? b) => (a, b) switch
    {
        (null, _) => b,
        (_, null) => a,
        _ => Math.Min(a.Value, b.Value),
    };

    private static decimal? Higher(decimal? a, decimal? b) => (a, b) switch
    {
        (null, _) => b,
        (_, null) => a,
        _ => Math.Max(a.Value, b.Value),
    };
}