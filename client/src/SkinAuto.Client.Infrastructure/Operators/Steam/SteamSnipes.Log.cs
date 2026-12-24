using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

internal static partial class SteamSnipesLog
{
    [LoggerMessage(
        EventId = 5701,
        Level = LogLevel.Information,
        Message = "Sniped {MarketHashName} on Steam at {Price} (listing {ListingId})")]
    public static partial void Sniped(this ILogger logger, string marketHashName, decimal price, string listingId);

    // Normal when polling rather than exceptional: something else took it while we were deciding.
    [LoggerMessage(
        EventId = 5702,
        Level = LogLevel.Debug,
        Message = "No Steam listing of {MarketHashName} left to buy")]
    public static partial void NothingListed(this ILogger logger, string marketHashName);

    [LoggerMessage(
        EventId = 5703,
        Level = LogLevel.Debug,
        Message = "The cheapest Steam listing of {MarketHashName} changed from {Wanted} to {Found} before we bought it")]
    public static partial void ListingMoved(this ILogger logger, string marketHashName, string wanted, string found);

    [LoggerMessage(
        EventId = 5704,
        Level = LogLevel.Information,
        Message = "Skipped {MarketHashName} on Steam: the cheapest copy moved to {Price}, above the {Cap} allowed")]
    public static partial void PriceMoved(this ILogger logger, string marketHashName, decimal price, decimal cap);

    // Said once per item, because the setting looks like it should work and silently never firing is worse.
    [LoggerMessage(
        EventId = 5705,
        Level = LogLevel.Information,
        Message = "{MarketHashName} is a Steam commodity: it has no individual listing, so sniping cannot apply to it")]
    public static partial void CommodityNotSnipeable(this ILogger logger, string marketHashName);

    [LoggerMessage(
        EventId = 5706,
        Level = LogLevel.Debug,
        Message = "Confirmed the Steam purchase of {MarketHashName} with confirmation {ConfirmationId}")]
    public static partial void PurchaseConfirmed(this ILogger logger, string marketHashName, string confirmationId);

    [LoggerMessage(
        EventId = 5707,
        Level = LogLevel.Warning,
        Message = "Steam refused the listings read for {MarketHashName} (eResult {Result}); the snipe is skipped this round")]
    public static partial void ListingsRefused(this ILogger logger, string marketHashName, int result);
}