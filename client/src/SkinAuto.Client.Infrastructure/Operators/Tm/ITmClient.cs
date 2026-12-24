using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Sending;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

// TM's /api/v2 surface, one method per endpoint and a game on every call. This was a port in Application
// until the multi-venue refactor: it is not an abstraction, it is this venue's wire shape, so it lives with the adapter that
// speaks it. TmOperator is what the application sees.
internal interface ITmClient
{
    Task<IReadOnlyList<ExpectedTrade>> GetExpectedTradesAsync(Game game, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PendingHandover>> GetPendingHandoversAsync(Game game, CancellationToken cancellationToken = default);

    Task AckHandoverAsync(Game game, TradeOfferId offer, CancellationToken cancellationToken = default);

    Task<TmBalance> GetBalanceAsync(Game game, CancellationToken cancellationToken = default);

    Task<ulong?> ResolveAccountSteamIdAsync(string key, CancellationToken cancellationToken = default);

    Task<string> GetWsTokenAsync(Game game, CancellationToken cancellationToken = default);

    Task<BuyResult> BuyAsync(Game game, string marketHashName, decimal maxPrice, string customId, CancellationToken cancellationToken = default);

    Task<BuyResult> BuyByIdAsync(Game game, string listingId, decimal price, string customId, CancellationToken cancellationToken = default);

    Task<BuyInfo?> GetBuyInfoAsync(Game game, string customId, CancellationToken cancellationToken = default);

    Task<TmListing?> SearchCheapestAsync(Game game, string marketHashName, CancellationToken cancellationToken = default);

    Task<TmListing?> SearchCheapestSpecificAsync(Game game, string marketHashName, string phase, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<NameIdEntry>> GetNamesDictionaryAsync(Game game, CancellationToken cancellationToken = default);

    Task<OrderBookSnapshot> GetBookAsync(Game game, string marketHashName, string? phase, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, Quote>> GetMarketQuotesAsync(Game game, IReadOnlyCollection<string> marketHashNames, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, decimal>> GetActiveOrdersAsync(Game game, CancellationToken cancellationToken = default);

    Task SetOrderAsync(Game game, string marketHashName, string? phase, decimal price, int count, CancellationToken cancellationToken = default);

    Task DeleteOrderAsync(Game game, string marketHashName, string? phase, CancellationToken cancellationToken = default);

    Task<int> DeleteAllOrdersAsync(Game game, CancellationToken cancellationToken = default);

    Task<TmReadiness> CheckReadinessAsync(Game game, CancellationToken cancellationToken = default);

    Task<PresencePing> GoOnlineAsync(Game game, CancellationToken cancellationToken = default);

    Task GoOfflineAsync(Game game, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OrderFill>> GetOrderFillsAsync(Game game, CancellationToken cancellationToken = default);

    // A buy-order fill has no custom id to look up, so its delivery is read from history and the open trades instead.
    Task<BuyInfo?> GetFillDeliveryAsync(Game game, long itemId, CancellationToken cancellationToken = default);

    Task<ItemMarketInfo?> GetItemInfoAsync(Game game, string marketHashName, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InventoryItem>> GetInventoryAsync(Game game, CancellationToken cancellationToken = default);

    Task UpdateInventoryAsync(Game game, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SaleListing>> GetMyListingsAsync(Game game, CancellationToken cancellationToken = default);

    Task<int> MassListForSaleAsync(Game game, IReadOnlyList<SaleAdd> items, CancellationToken cancellationToken = default);

    Task<bool> SetSalePriceByHashAsync(Game game, string marketHashName, decimal price, CancellationToken cancellationToken = default);

    Task<int> RemoveAllFromSaleAsync(Game game, CancellationToken cancellationToken = default);
}

// The venue's own five setup flags. TmOperator turns each false into a ReadinessProblem the user can act on.
internal sealed record TmReadiness(bool KeyValid, bool TradeLink, bool TradeCheck, bool NoTempBan, bool SteamApiKey);

internal sealed record TmBalance(decimal Amount, string Currency);

internal sealed record TmListing(string MarketHashName, decimal Price, string? Id = null);

internal sealed record NameIdEntry(long NameId, string MarketHashName);