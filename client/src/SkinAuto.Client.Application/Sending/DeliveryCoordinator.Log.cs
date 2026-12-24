using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Sending;

internal static partial class DeliveryCoordinatorLog
{
    [LoggerMessage(
        EventId = 6231,
        Level = LogLevel.Information,
        Message = "Delivered {Operator} sale as trade offer {TradeOfferId} ({Items} item(s)); needs confirmation: {NeedsConfirmation}")]
    public static partial void Delivered(this ILogger logger, OperatorId? @operator, string tradeOfferId, int items, bool needsConfirmation);

    [LoggerMessage(
        EventId = 6232,
        Level = LogLevel.Warning,
        Message = "{Operator} sale to {Partner} could not be delivered: {Error}")]
    public static partial void DeliveryRejected(this ILogger logger, OperatorId? @operator, ulong partner, string? error);

    [LoggerMessage(
        EventId = 6233,
        Level = LogLevel.Warning,
        Message = "Sending the {Operator} delivery offer to {Partner} threw; retrying next cycle")]
    public static partial void SendFailed(this ILogger logger, OperatorId? @operator, ulong partner, Exception exception);

    [LoggerMessage(
        EventId = 6234,
        Level = LogLevel.Warning,
        Message = "{Operator} could not report the items it is waiting for; its sales are not being delivered this cycle")]
    public static partial void HandoversUnavailable(this ILogger logger, OperatorId? @operator, Exception exception);

    [LoggerMessage(
        EventId = 6235,
        Level = LogLevel.Warning,
        Message = "{Operator} was not told about trade offer {TradeOfferId}; the item is sent but the venue may not see it yet")]
    public static partial void AckFailed(this ILogger logger, OperatorId? @operator, string tradeOfferId, Exception exception);

    [LoggerMessage(
        EventId = 6236,
        Level = LogLevel.Information,
        Message = "Dry run: would deliver {Items} item(s) to {Partner} for {Operator}")]
    public static partial void WouldDeliver(this ILogger logger, OperatorId? @operator, ulong partner, int items);

    [LoggerMessage(
        EventId = 6237,
        Level = LogLevel.Debug,
        Message = "{Operator} asset {Asset} already has confirmed trade offer {TradeOfferId} out; waiting for the buyer")]
    public static partial void AlreadyOffered(this ILogger logger, OperatorId? @operator, long asset, string tradeOfferId);

    [LoggerMessage(
        EventId = 6238,
        Level = LogLevel.Information,
        Message = "{Operator} asset {Asset}: cancelling unaccepted trade offer {TradeOfferId} and re-requesting a fresh one")]
    public static partial void ReplacingStaleOffer(this ILogger logger, OperatorId? @operator, long asset, string tradeOfferId);

    [LoggerMessage(
        EventId = 6239,
        Level = LogLevel.Information,
        Message = "Confirmed {Operator} delivery offer {TradeOfferId}; accepted: {Confirmed}")]
    public static partial void DeliveryConfirmed(this ILogger logger, OperatorId? @operator, string tradeOfferId, bool confirmed);

    [LoggerMessage(
        EventId = 6240,
        Level = LogLevel.Warning,
        Message = "Steam gave no confirmation list while confirming {Operator} delivery offer {TradeOfferId}; retrying next cycle")]
    public static partial void ConfirmationsUnavailable(this ILogger logger, OperatorId? @operator, string tradeOfferId);

    [LoggerMessage(
        EventId = 6241,
        Level = LogLevel.Information,
        Message = "{Operator} delivery offer {TradeOfferId} is not in Steam's confirmation list yet; retrying next cycle")]
    public static partial void ConfirmationNotPendingYet(this ILogger logger, OperatorId? @operator, string tradeOfferId);

    [LoggerMessage(
        EventId = 6242,
        Level = LogLevel.Warning,
        Message = "Confirming {Operator} delivery offer {TradeOfferId} threw; the offer is sent but unconfirmed")]
    public static partial void ConfirmOwnFailed(this ILogger logger, OperatorId? @operator, string tradeOfferId, Exception exception);

    [LoggerMessage(
        EventId = 6243,
        Level = LogLevel.Debug,
        Message = "{Operator} asset {Asset} was refused recently; holding off before trying to deliver it again")]
    public static partial void DeliveryCoolingDown(this ILogger logger, OperatorId? @operator, long asset);

    [LoggerMessage(
        EventId = 6244,
        Level = LogLevel.Information,
        Message = "Steam would not cancel {Operator} trade offer {TradeOfferId}; leaving it up rather than sending a second")]
    public static partial void StaleOfferNotCancelled(this ILogger logger, OperatorId? @operator, string tradeOfferId);

    [LoggerMessage(
        EventId = 6245,
        Level = LogLevel.Warning,
        Message = "{Operator} handover for {Partner} names no items; holding the sale rather than sending an empty offer")]
    public static partial void EmptyHandover(this ILogger logger, OperatorId? @operator, ulong partner);

    [LoggerMessage(
        EventId = 6246,
        Level = LogLevel.Warning,
        Message = "Delivering the {Operator} sale to {Partner} threw; the rest of the cycle continues")]
    public static partial void DeliveryFailed(this ILogger logger, OperatorId? @operator, ulong partner, Exception exception);
}