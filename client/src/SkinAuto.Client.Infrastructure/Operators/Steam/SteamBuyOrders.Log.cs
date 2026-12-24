using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

internal static partial class SteamBuyOrdersLog
{
    [LoggerMessage(
        EventId = 5601,
        Level = LogLevel.Information,
        Message = "Placed a Steam buy order for {MarketHashName} at {Price} x{Count} (order {OrderId})")]
    public static partial void OrderPlaced(this ILogger logger, string marketHashName, decimal price, int count, string orderId);

    [LoggerMessage(
        EventId = 5602,
        Level = LogLevel.Information,
        Message = "Cancelled the Steam buy order {OrderId} for {MarketHashName} (accepted: {Accepted})")]
    public static partial void OrderCancelled(this ILogger logger, string marketHashName, string orderId, bool accepted);

    [LoggerMessage(
        EventId = 5603,
        Level = LogLevel.Debug,
        Message = "Confirmed the Steam buy order for {MarketHashName} with confirmation {ConfirmationId}")]
    public static partial void OrderConfirmed(this ILogger logger, string marketHashName, string confirmationId);

    // A bid under one tick rounds to nothing, and posting a zero would be Steam's error to explain rather than ours.
    [LoggerMessage(
        EventId = 5604,
        Level = LogLevel.Warning,
        Message = "Skipped a Steam buy order for {MarketHashName}: {Price} is below one tick of the wallet's increment")]
    public static partial void OrderPriceBelowTick(this ILogger logger, string marketHashName, decimal price);
}