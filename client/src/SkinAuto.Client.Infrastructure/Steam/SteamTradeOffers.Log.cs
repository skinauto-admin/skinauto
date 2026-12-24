using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Steam;

internal static partial class SteamTradeOffersLog
{
    [LoggerMessage(
        EventId = 6221,
        Level = LogLevel.Information,
        Message = "Sent trade offer {TradeOfferId} to {Partner} with {Items} item(s); needs confirmation: {NeedsConfirmation}")]
    public static partial void Sent(this ILogger logger, string tradeOfferId, ulong partner, int items, bool needsConfirmation);

    [LoggerMessage(
        EventId = 6222,
        Level = LogLevel.Warning,
        Message = "Steam refused the trade offer to {Partner}: {Error}")]
    public static partial void SendRejected(this ILogger logger, ulong partner, string? error);

    [LoggerMessage(EventId = 6225, Level = LogLevel.Information, Message = "Cancelled trade offer {TradeOfferId}")]
    public static partial void Cancelled(this ILogger logger, string tradeOfferId);

    [LoggerMessage(EventId = 6226, Level = LogLevel.Warning, Message = "Steam refused to cancel trade offer {TradeOfferId}: {Error}")]
    public static partial void CancelRejected(this ILogger logger, string tradeOfferId, string error);

    [LoggerMessage(EventId = 6227, Level = LogLevel.Warning, Message = "No usable Steam web session; cannot move items this cycle")]
    public static partial void NoWebSession(this ILogger logger);

    [LoggerMessage(EventId = 6228, Level = LogLevel.Information, Message = "Accepted trade offer {TradeOfferId} from {Partner} as trade {TradeId}")]
    public static partial void Accepted(this ILogger logger, string tradeOfferId, ulong partner, string tradeId);

    [LoggerMessage(EventId = 6229, Level = LogLevel.Warning, Message = "Steam refused to accept trade offer {TradeOfferId}: {Error}")]
    public static partial void AcceptRejected(this ILogger logger, string tradeOfferId, string error);

    [LoggerMessage(EventId = 6230, Level = LogLevel.Warning, Message = "Could not read trade offer {TradeOfferId}: {Error}")]
    public static partial void OfferUnreadable(this ILogger logger, string tradeOfferId, string error);
}