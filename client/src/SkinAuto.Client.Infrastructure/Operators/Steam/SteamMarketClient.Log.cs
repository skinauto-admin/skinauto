using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

internal static partial class SteamMarketClientLog
{
    [LoggerMessage(
        EventId = 5506,
        Level = LogLevel.Warning,
        Message = "Steam quoted the price history of '{MarketHashName}' in currency {Quoted} but the wallet is {Wallet}; "
            + "showing no hints rather than prices in the wrong money")]
    public static partial void PriceHistoryCurrencyMismatch(
        this ILogger logger, string marketHashName, int quoted, int wallet);

    [LoggerMessage(
        EventId = 5501,
        Level = LogLevel.Warning,
        Message = "Steam served an inventory page with no wallet in it; keeping the last one read")]
    public static partial void WalletUnreadable(this ILogger logger);

    // The status is the diagnosis: 302 means Steam would not take the cookie for the web audience, 401/403 that the
    // session is spent, 429 that we are throttled. Without it the user only ever hears "check your connection".
    [LoggerMessage(
        EventId = 5502,
        Level = LogLevel.Warning,
        Message = "Steam refused the inventory page with HTTP {Status} (redirect: {Location}); the wallet, and so Steam trading, stays unavailable")]
    public static partial void WalletRequestRejected(this ILogger logger, int status, string location, Exception exception);

    [LoggerMessage(
        EventId = 5503,
        Level = LogLevel.Warning,
        Message = "Could not reach Steam for the inventory page; the wallet stays unavailable")]
    public static partial void WalletUnreachable(this ILogger logger, Exception exception);

    // The status and the body together say whether the listing simply sold or something is actually wrong.
    [LoggerMessage(
        EventId = 5505,
        Level = LogLevel.Debug,
        Message = "Steam refused to sell listing {ListingId}: HTTP {Status} {Body}")]
    public static partial void ListingRefused(this ILogger logger, string listingId, int status, string body);

    [LoggerMessage(
        EventId = 5504,
        Level = LogLevel.Warning,
        Message = "Steam declined to cancel buy order {OrderId}: {Error}")]
    public static partial void CancelRejected(this ILogger logger, string orderId, string error);

    // A listing that sold between the read and the removal is refused here too, which is why this is not an error: the
    // sweep reads its own listings again next cycle and finds it gone.
    [LoggerMessage(
        EventId = 5507,
        Level = LogLevel.Warning,
        Message = "Steam declined to remove listing {ListingId}: HTTP {Status} {Body}")]
    public static partial void ListingRemovalRejected(this ILogger logger, string listingId, int status, string body);
}