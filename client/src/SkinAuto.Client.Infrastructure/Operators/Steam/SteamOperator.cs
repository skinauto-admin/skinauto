using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Persistence;
using System.Globalization;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// The Steam Community Market as a trading venue, which is a different thing from Steam as custody: the authenticator and
// the trade confirmations are core and live in Domain/Custody, while this is one venue among several. Reads, resting buy
// orders, buy-now and selling - every coordinator discovers what a venue can do by its capability interfaces and skips
// what it cannot find.
internal sealed class SteamOperator(
    SteamMarketClient market,
    SteamWalletCache wallets,
    SteamEligibilityCache eligibility,
    ISteamSessionManager sessions,
    SteamMarketConfigStore settings,
    SteamBuyOrders buyOrders,
    SteamSnipes snipes,
    SteamListings listings,
    SteamIconCache icons,
    ILogger<SteamOperator> logger,
    ISteamConfirmations confirmations)
    : IOperator, IOperatorQuotes, IOperatorBidding, IOperatorBuying, IOperatorSelling, IOperatorInventory, IOperatorAccount,
      IOperatorLinkResolver
{
    public OperatorId Id => OperatorId.Steam;

    public OperatorRules Rules => RulesFor(wallets.Last);

    // The two prices come off the wallet, never a constant: the Steam Market probes measured a UAH tick of 1.00, so a hardcoded 0.01 would
    // have Steam reject or silently round every order. Both are gross, as everywhere - MinListingPrice is what the
    // cheapest possible listing costs a *buyer*, which the fee minimums put at 3.00 even though the seller need only
    // receive 1.00. Rules is synchronous and so can only report a wallet already read; readiness refuses to trade before
    // then, which is what keeps the fallbacks here unreachable.
    private static OperatorRules RulesFor(SteamWallet? wallet) => new(
        OperatorId.Steam,
        MinListingPrice: wallet is null ? 0.01m : new SteamFees(wallet).GrossMinListingPrice(),
        PriceTick: wallet?.PriceTick ?? 0.01m,
        // Resting orders are Steam's primary buy path and cost one request per price change rather than one per cycle.
        // Sniping is polled rather than pushed, since Steam publishes nobody else's listings - and it only applies to
        // items with individually addressable listings, which the adapter checks per item rather than claiming here.
        SupportsBuyOrders: true,
        SupportsSnipe: true,
        // ~171 req/min measured, one request per quote: a 50-item watch list cycles in about 18 seconds at this spacing.
        DefaultPollInterval: SteamMarketBudget.DefaultPollInterval,
        RequestSpacing: SteamMarketBudget.RequestInterval,
        // Undocumented web access against the user's main account, so it ships off and stays off until they say so.
        EnabledByDefault: false);

    // A grouped page is still Steam's link, so Steam claims it and then explains why it cannot be watched - refusing to
    // claim it would only produce "no venue recognises this link", which is not the problem.
    public bool Owns(Uri itemLink) =>
        SteamMarketLink.TryParse(itemLink) is not null || SteamMarketLink.IsGroupLink(itemLink);

    public ItemRef Parse(Uri itemLink)
    {
        if (SteamMarketLink.TryParse(itemLink) is { } parsed)
        {
            return new ItemRef(parsed.MarketHashName, null, SteamApps.Ref(parsed.AppId));
        }

        var message = SteamMarketLink.IsGroupLink(itemLink)
            ? "That Steam page covers every wear of the skin at once. Choose the wear you want on Steam - the link "
              + "picks up your choice - then copy it again."
            : "That isn't a link to a Steam Market listing for a game this app supports.";
        throw new DomainException(new DomainError(message, "link"));
    }

    // Steam's own market page is what the user copies, and since the update that page is addressed by a group id with the
    // wear as a filter - so the link is resolved the way the page resolves it, through the group's listings. Null when the
    // filters leave more than one item, which is the "pick a wear" case rather than a failure.
    public async Task<ItemRef?> ResolveLinkAsync(Uri itemLink, CancellationToken cancellationToken = default)
    {
        if (SteamMarketLink.TryParseGroup(itemLink) is not { } group)
        {
            return null;
        }

        var name = await market.ResolveGroupAsync(group.AppId, group.BucketGroupId, group.Filters, cancellationToken);
        return name is null ? null : new ItemRef(name, null, SteamApps.Ref(group.AppId));
    }

    public bool OwnsRef(string? operatorRef) => SteamApps.TryParse(operatorRef, out _);

    public string? RefLabel(string? operatorRef) => SteamApps.Label(operatorRef);

    // Steam's market page addresses one item, not one listing, so listingId has nothing to select.
    public Uri ItemUrl(ItemRef item, string? listingId = null) =>
        SteamMarketLink.ItemUrl(SteamApps.Require(item.OperatorRef), item.MarketHashName);

    // Steam's image CDN is keyed by the item's icon hash, which an ItemRef cannot carry - so the thumbnail is whatever
    // an earlier read of this item's description learned, and null until one has happened.
    public Uri? ImageUrl(ItemRef item, int width) =>
        SteamApps.TryParse(item.OperatorRef, out var appId) && icons.Find(appId, item.MarketHashName) is { } icon
            ? SteamMarketLink.ImageUrl(icon, width)
            : null;

    public async Task<OperatorReadiness> CheckReadinessAsync(CancellationToken cancellationToken = default)
    {
        if (!await sessions.HasSessionAsync(cancellationToken))
        {
            return new OperatorReadiness(false, false, [new ReadinessProblem(
                "operators.steam.noSession", "Connect Steam before trading.", "/steam")]);
        }

        // Unaccepted consent is genuinely "not set up": there is no credential to add here, the acknowledgement is the whole
        // of what standing this venue up costs, and it is also the only thing that switches it on. Returning before the
        // wallet read below is what makes that silent: every one of these calls is undocumented access to the user's main
        // account, so a venue they have not agreed to must not be touched even to check on itself.
        if (await settings.AcceptedAtAsync(cancellationToken) is null)
        {
            return new OperatorReadiness(false, false, [new ReadinessProblem(
                "operators.steam.noConsent",
                "Read what trading on the Steam Market risks, and accept it, before this market can be used.",
                "/operators")]);
        }

        // Every Steam market write needs a mobile confirmation - measured, not assumed - and auto-confirm stays paused
        // until the authenticator is backed up. So a venue that cannot confirm cannot trade here at all, and saying so
        // up front is the difference between one clear message and an order per cycle left hanging for the user.
        if (!await confirmations.IsReadyAsync(cancellationToken))
        {
            return new OperatorReadiness(true, true, [new ReadinessProblem(
                "operators.steam.noConfirmations",
                "Finish linking and backing up your Steam authenticator: every order on the Steam Market needs a "
                + "confirmation, and the bot will not place one it cannot confirm itself.",
                "/steam")]);
        }

        // The wallet is not just the balance: it is the only statement of this account's tick, fee split and listing
        // minimum, so a venue that has not produced one cannot price anything and is not ready.
        var wallet = await market.GetWalletAsync(cancellationToken);
        if (wallet is null)
        {
            return new OperatorReadiness(true, true, [new ReadinessProblem(
                "operators.steam.unreachable", "Couldn't read your Steam wallet. Check your connection and that Steam is still signed in.")]);
        }

        // Read off the gate the wallet request just passed, so it costs no request of its own. Only a stated refusal
        // counts: an unread verdict means nobody has been through the gate yet, which is not the same as being barred.
        if (await sessions.GetSteamIdAsync(cancellationToken) is { } steamId
            && eligibility.For(steamId) is { Allowed: false } barred)
        {
            return new OperatorReadiness(true, true, [new ReadinessProblem(
                "operators.steam.notMarketEligible",
                barred.AllowedAt is { } at
                    ? $"Steam won't let this account use the Community Market until "
                        + $"{at.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture)}. Trading here stays off until then."
                    : "Steam won't let this account use the Community Market yet. Check the Market on Steam for what it's waiting for.",
                "/steam")]);
        }

        return SteamCurrencies.TryFrom(wallet.CurrencyId) is null
            ? new OperatorReadiness(true, true, [new ReadinessProblem(
                "operators.steam.unknownCurrency",
                $"Steam reports a wallet currency this build doesn't recognise (code {wallet.CurrencyId}). Let us know and we'll add it - "
                + "trading stays off until then, because pricing against a currency we can't name would be guesswork.")])
            : new OperatorReadiness(true, true, []);
    }

    // Reads only. This runs inside the trading pass, which is already writing purchase logs on the single SQLite writer, so
    // learning an icon here must never itself write: a description read would save a facts row and the two collide as
    // "database is locked", failing the whole venue's pass. Rows first described by a snipe or a paste get their picture
    // back after a restart; one never described stays blank until something outside the pass describes it.
    private async Task EnsureIconAsync(ItemRef item, CancellationToken cancellationToken)
    {
        if (!SteamApps.TryParse(item.OperatorRef, out var appId) || icons.Find(appId, item.MarketHashName) is not null)
        {
            return;
        }

        try
        {
            await market.WarmIconAsync(appId, item.MarketHashName, cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.IconUnavailable(item.MarketHashName, e);
        }
    }

    public Task<OrderBookSnapshot> GetBookAsync(ItemRef item, CancellationToken cancellationToken = default) =>
        market.GetBookAsync(SteamApps.Require(item.OperatorRef), item.MarketHashName, cancellationToken);

    public async Task<IReadOnlyDictionary<string, Quote>> GetQuotesAsync(IReadOnlyCollection<ItemRef> items, CancellationToken cancellationToken = default)
    {
        var quotes = new Dictionary<string, Quote>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            // The icon cache is in-memory, so after a restart every Steam row would render without a picture. This is the
            // one place that runs asynchronously for exactly the items on screen, so a missing icon is learned here - once
            // ever, because the description read behind it persists what it finds.
            await EnsureIconAsync(item, cancellationToken);

            var book = await GetBookAsync(item, cancellationToken);
            quotes[item.MarketHashName] = new Quote(
                book.Asks.Count > 0 ? book.Asks[0].Price : null,
                book.Bids.Count > 0 ? book.Bids[0].Price : null);
        }

        return quotes;
    }

    // Steam's daily medians, measured 2026-09-19 (the Steam Market probes). Gross, like every other price this venue quotes, so a sell
    // rule converts with NetFrom exactly as it does for a book price.
    public Task<ItemMarketInfo?> GetHistoryAsync(ItemRef item, CancellationToken cancellationToken = default) =>
        market.GetPriceHistoryAsync(SteamApps.Require(item.OperatorRef), item.MarketHashName, cancellationToken);

    public Task<CheapestOffer?> GetCheapestAsync(ItemRef item, CancellationToken cancellationToken = default) =>
        snipes.GetCheapestAsync(item, cancellationToken);

    public Task<BuyResult> BuyAsync(ItemRef item, decimal maxPrice, string reference, CancellationToken cancellationToken = default) =>
        snipes.BuyAsync(item, maxPrice, reference, cancellationToken);

    public Task<BuyResult> BuyOfferAsync(ItemRef item, string offerId, decimal price, string reference, CancellationToken cancellationToken = default) =>
        snipes.BuyOfferAsync(item, offerId, price, reference, cancellationToken);

    public Task<BuyInfo?> GetPurchaseAsync(ItemRef item, string reference, CancellationToken cancellationToken = default) =>
        SteamSnipes.GetPurchaseAsync(item, reference, cancellationToken);

    // A Steam Market fill lands straight in the inventory: there is no offer to accept.
    public Task<BuyInfo?> GetFillDeliveryAsync(ItemRef item, long itemId, CancellationToken cancellationToken = default) =>
        Task.FromResult<BuyInfo?>(new BuyInfo("delivered", null));

    public Task PlaceOrderAsync(ItemRef item, decimal price, int count, CancellationToken cancellationToken = default) =>
        buyOrders.PlaceOrderAsync(item, price, count, cancellationToken);

    public Task CancelOrderAsync(ItemRef item, CancellationToken cancellationToken = default) =>
        buyOrders.CancelOrderAsync(item, cancellationToken);

    public Task<IReadOnlyList<RestingOrder>> GetActiveOrdersAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default) =>
        buyOrders.GetActiveOrdersAsync(inPlay, cancellationToken);

    public Task<IReadOnlyList<OrderFill>> GetFillsAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default) =>
        buyOrders.GetFillsAsync(inPlay, cancellationToken);

    public Task<int> CancelAllOrdersAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default) =>
        buyOrders.CancelAllOrdersAsync(inPlay, cancellationToken);

    public Task<IReadOnlyList<SaleListing>> GetListingsAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default) =>
        listings.GetListingsAsync(inPlay, cancellationToken);

    public Task ListAsync(IReadOnlyList<SaleAdd> items, CancellationToken cancellationToken = default) =>
        listings.ListAsync(items, cancellationToken);

    public Task<bool> RepriceAsync(ItemRef item, decimal price, CancellationToken cancellationToken = default) =>
        listings.RepriceAsync(item, price, cancellationToken);

    public Task RemoveAsync(ItemRef item, CancellationToken cancellationToken = default) =>
        listings.RemoveAsync(item, cancellationToken);

    public Task<int> RemoveAllAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default) =>
        listings.RemoveAllAsync(inPlay, cancellationToken);

    public Task<IReadOnlyList<InventoryItem>> GetInventoryAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default) =>
        LoadInventoryAsync(AppsIn(inPlay), cancellationToken);

    // Steam *is* the custody: there is no mirror of our holdings for it to go and re-read.
    public Task RefreshInventoryAsync(IReadOnlyCollection<ItemRef> inPlay, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task RefreshAllInventoryAsync(CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<IReadOnlyList<InventoryItem>> GetAllInventoryAsync(CancellationToken cancellationToken = default) =>
        LoadInventoryAsync(SteamApps.All, cancellationToken);

    public async Task<OperatorBalance> GetBalanceAsync(CancellationToken cancellationToken = default)
    {
        var wallet = await market.GetWalletAsync(cancellationToken)
            ?? throw new InvalidOperationException("Steam did not return a wallet.");
        var currency = SteamCurrencies.TryFrom(wallet.CurrencyId)
            ?? throw new InvalidOperationException($"Steam wallet currency {wallet.CurrencyId} is not one this build recognises.");
        return new OperatorBalance(wallet.Balance, currency.Code);
    }

    // Steam has no per-venue credential to check: the account it trades on is by definition the one the app is signed
    // into, which is also why the server's single-user lock anchors on that SteamID rather than on a key.
    public Task<ulong?> ResolveOwnerSteamIdAsync(string credential, CancellationToken cancellationToken = default) =>
        sessions.GetSteamIdAsync(cancellationToken);

    private static int[] AppsIn(IReadOnlyCollection<ItemRef> inPlay) =>
        [.. inPlay.Select(i => SteamApps.Require(i.OperatorRef)).Distinct()];

    private async Task<IReadOnlyList<InventoryItem>> LoadInventoryAsync(IEnumerable<int> apps, CancellationToken cancellationToken)
    {
        var items = new List<InventoryItem>();
        foreach (var appId in apps)
        {
            items.AddRange(await market.GetInventoryAsync(appId, cancellationToken));
        }

        return items;
    }
}