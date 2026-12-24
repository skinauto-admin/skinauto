using Microsoft.Extensions.Logging;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

internal static partial class SteamListingsLog
{
    [LoggerMessage(
        EventId = 5801,
        Level = LogLevel.Information,
        Message = "Listed asset {AssetId} on the Steam Market at {Gross} gross ({Net} to us)")]
    public static partial void Listed(this ILogger logger, long assetId, decimal gross, decimal net);

    [LoggerMessage(
        EventId = 5802,
        Level = LogLevel.Information,
        Message = "Removed the Steam listing of {MarketHashName} ({ListingId}); accepted: {Removed}")]
    public static partial void ListingRemoved(this ILogger logger, string marketHashName, string listingId, bool removed);

    // Debug rather than information: on a busy sweep this is the common case, and it is what the hysteresis is for.
    [LoggerMessage(
        EventId = 5803,
        Level = LogLevel.Debug,
        Message = "Held the Steam listing of {MarketHashName} at {Current} rather than moving to {Target}: under the {Threshold} threshold")]
    public static partial void RepriceSkipped(
        this ILogger logger, string marketHashName, decimal current, decimal target, decimal threshold);

    // Steam states a minimum the seller must receive, and a gross that converts below it is a rule the user can fix -
    // not an error worth throwing over, since the rest of the sweep is still good.
    [LoggerMessage(
        EventId = 5804,
        Level = LogLevel.Warning,
        Message = "Not listing asset {AssetId} at {Gross}: it pays less than Steam's {Minimum} minimum to the seller")]
    public static partial void ListingBelowMinimum(this ILogger logger, long assetId, decimal gross, decimal minimum);

    // The three ways the confirmation match can come up empty. Each leaves the listing unconfirmed and therefore
    // unpublished, which the next sweep sees as "not listed" and retries - so none of them is silent data loss.
    [LoggerMessage(
        EventId = 5805,
        Level = LogLevel.Warning,
        Message = "Steam wants a confirmation for the listing of asset {AssetId} but lists no pending listing for it")]
    public static partial void ListingConfirmationNotFound(this ILogger logger, long assetId);

    [LoggerMessage(
        EventId = 5806,
        Level = LogLevel.Warning,
        Message = "Steam would not list pending confirmations, so listing {ListingId} stays unconfirmed")]
    public static partial void ConfirmationsUnavailable(this ILogger logger, string listingId);

    [LoggerMessage(
        EventId = 5807,
        Level = LogLevel.Warning,
        Message = "No pending confirmation carries listing {ListingId} as its creator; leaving it for the user")]
    public static partial void ListingConfirmationNotPending(this ILogger logger, string listingId);

    [LoggerMessage(
        EventId = 5808,
        Level = LogLevel.Information,
        Message = "Confirmed the Steam listing {ListingId}; accepted: {Confirmed}")]
    public static partial void ListingConfirmed(this ILogger logger, string listingId, bool confirmed);
}