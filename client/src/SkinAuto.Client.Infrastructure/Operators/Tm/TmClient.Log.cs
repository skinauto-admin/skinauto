using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

internal static partial class TmClientLog
{
    [LoggerMessage(EventId = 5401, Level = LogLevel.Warning, Message = "Market rejected online ping for {Game}: {Reason}")]
    public static partial void OnlinePingRejected(this ILogger logger, Game game, string reason);

    [LoggerMessage(EventId = 5402, Level = LogLevel.Warning, Message = "No Steam token available; cannot go online for {Game}. Connect Steam in Settings.")]
    public static partial void SteamTokenMissing(this ILogger logger, Game game);

    [LoggerMessage(EventId = 5403, Level = LogLevel.Information, Message = "Reprice {Game} '{Hash}' -> {Units} {Currency}: success={Success} error={Error}")]
    public static partial void SaleRepriced(this ILogger logger, Game game, string hash, int units, string currency, bool success, string? error);

    [LoggerMessage(EventId = 5404, Level = LogLevel.Warning, Message = "List rejected {Game} asset {Asset}: {Error}")]
    public static partial void SaleListRejected(this ILogger logger, Game game, long asset, string error);

    [LoggerMessage(EventId = 5405, Level = LogLevel.Debug, Message = "No active {Game} trades reported: {Error}")]
    public static partial void NoTradesReported(this ILogger logger, Game game, string? error);

    [LoggerMessage(
        EventId = 5411,
        Level = LogLevel.Information,
        Message = "{Game} has {Count} sold item(s) the market is still waiting for: [{ItemIds}]")]
    public static partial void HandoverPending(this ILogger logger, Game game, int count, string itemIds);

    [LoggerMessage(
        EventId = 5412,
        Level = LogLevel.Information,
        Message = "{Game} is online with p2p={P2p} steamApiKey={SteamApiKey}")]
    public static partial void OnlinePing(this ILogger logger, Game game, bool p2p, bool steamApiKey);

    [LoggerMessage(EventId = 5413, Level = LogLevel.Debug, Message = "No {Game} items awaiting handover: {Error}")]
    public static partial void NoHandoversReported(this ILogger logger, Game game, string? error);

    [LoggerMessage(
        EventId = 5414,
        Level = LogLevel.Warning,
        Message = "{Game} handover template for partner {Partner} is unusable (missing token, message or assets); holding the sale")]
    public static partial void HandoverTemplateUnusable(this ILogger logger, Game game, ulong partner);

    [LoggerMessage(EventId = 5415, Level = LogLevel.Warning, Message = "{Game} would not acknowledge trade offer {TradeOfferId}: {Error}")]
    public static partial void HandoverAckRejected(this ILogger logger, Game game, string tradeOfferId, string? error);

    [LoggerMessage(
        EventId = 5421,
        Level = LogLevel.Information,
        Message = "{Game} inventory: {Returned} returned -> {Parsed} usable, {Dropped} unreadable, {Locked} not sellable yet")]
    public static partial void InventoryFetched(this ILogger logger, Game game, int returned, int parsed, int dropped, int locked);

    [LoggerMessage(
        EventId = 5422,
        Level = LogLevel.Warning,
        Message = "{Game} inventory unavailable (success={Success}); treating as empty, so items the venue holds will not be offered")]
    public static partial void InventoryUnavailable(this ILogger logger, Game game, bool success);
}