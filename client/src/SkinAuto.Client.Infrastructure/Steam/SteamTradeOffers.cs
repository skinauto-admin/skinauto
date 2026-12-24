using Microsoft.Extensions.Logging;
using Refit;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Infrastructure.Operators.Steam;
using System.Net;
using System.Text.Json;

namespace SkinAuto.Client.Infrastructure.Steam;

// Reuses SteamMarketSession rather than building a second cookie: it already mints the one web credential this app holds,
// and Steam checks the sessionid form field against that same cookie - two builders would drift and fail the check.
internal sealed class SteamTradeOffers(
    SteamMarketSession session,
    SteamCommunityClient community,
    SteamWebApiClient webApi,
    ILogger<SteamTradeOffers> logger) : ISteamTradeOffers
{
    // Steam's ETradeOfferState: 2 is the only state an offer can still be accepted in.
    private const int ActiveState = 2;

    public async Task<TradeOfferSendResult?> SendAsync(TradeOfferDraft draft, CancellationToken cancellationToken = default)
    {
        if (draft.Items.Count == 0)
        {
            return TradeOfferSendResult.Rejected("The venue gave no items to send.");
        }

        if (await session.TryGetAsync(cancellationToken) is not { } credential)
        {
            logger.NoWebSession();
            return null;
        }

        var form = new Dictionary<string, object>
        {
            ["sessionid"] = credential.SessionId,
            ["serverid"] = 1,
            ["partner"] = draft.Partner.SteamId64,
            ["tradeoffermessage"] = draft.Message,
            ["json_tradeoffer"] = Offer(draft.Items),
            ["trade_offer_create_params"] = JsonSerializer.Serialize(new { trade_offer_access_token = draft.AccessToken }),
        };

        SendOfferResponse response;
        try
        {
            response = await community.Api.SendTradeOfferAsync(
                credential.Cookie, Referer(draft), form, cancellationToken);
        }
        catch (ApiException e)
        {
            // Steam answered, and refused. It says so with a status and an HTML body rather than the JSON error field
            // below, so without this the refusal escapes as an exception and the caller cannot tell it from the network
            // being down - one is a standing reason to stop and tell the user, the other is worth retrying in 20s.
            logger.SendRejected(draft.Partner.SteamId64, e.StatusCode.ToString());
            return TradeOfferSendResult.Rejected(Reason(e.StatusCode));
        }

        if (response.TradeOfferId is not { Length: > 0 } id)
        {
            logger.SendRejected(draft.Partner.SteamId64, response.Error);
            return TradeOfferSendResult.Rejected(response.Error);
        }

        logger.Sent(id, draft.Partner.SteamId64, draft.Items.Count, response.NeedsMobileConfirmation);
        return TradeOfferSendResult.Sent(new TradeOfferId(id), response.NeedsMobileConfirmation);
    }

    // Steam sends no machine-readable reason for a refused send, so the status is all there is to go on. 500 is the one
    // worth naming: it is what Steam answers when the item cannot be put in an offer at all, and by far the most common
    // cause is one of its own Market listings holding the copy - which only the user can clear. Every other status stays
    // a plain statement of what happened rather than a guess at why.
    private static string Reason(HttpStatusCode status) => status switch
    {
        HttpStatusCode.InternalServerError =>
            "Steam refused the offer. If this copy is also listed on the Steam Market, remove that listing - Steam will " +
            "not put an item one of its own listings is holding into a trade.",
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
            "Steam rejected the session. Reconnect Steam and the next delivery will retry.",
        HttpStatusCode.TooManyRequests => "Steam is rate-limiting this account; the next cycle retries.",
        _ => $"Steam answered {(int)status} when sending the offer.",
    };

    public async Task<bool> CancelAsync(TradeOfferId offer, CancellationToken cancellationToken = default)
    {
        if (await session.TryGetAsync(cancellationToken) is not { } credential)
        {
            logger.NoWebSession();
            return false;
        }

        var form = new Dictionary<string, object> { ["sessionid"] = credential.SessionId };
        CancelOfferResponse response;
        try
        {
            response = await community.Api.CancelTradeOfferAsync(credential.Cookie, offer.Value, form, cancellationToken);
        }
        catch (ApiException e)
        {
            // Same shape as a refused send: Steam answers a cancel it will not do with a status and HTML, not the JSON
            // error field. The commonest cause is the buyer having just accepted the offer - a refusal the caller must
            // see as "it is still up", never as an exception that takes the rest of the cycle with it.
            logger.CancelRejected(offer.Value, e.StatusCode.ToString());
            return false;
        }

        if (response.Error is { Length: > 0 } error)
        {
            logger.CancelRejected(offer.Value, error);
            return false;
        }

        logger.Cancelled(offer.Value);
        return true;
    }

    public async Task<IncomingOffer?> FindAsync(TradeOfferId offer, CancellationToken cancellationToken = default)
    {
        if (await session.TryGetAsync(cancellationToken) is not { } credential)
        {
            logger.NoWebSession();
            return null;
        }

        GetTradeOfferResponse response;
        try
        {
            response = await webApi.Api.GetTradeOfferAsync(credential.AccessToken, offer.Value, cancellationToken);
        }
        catch (ApiException e)
        {
            logger.OfferUnreadable(offer.Value, e.StatusCode.ToString());
            return null;
        }

        if (response.Response?.Offer is not { TradeOfferId.Length: > 0 } found)
        {
            logger.OfferUnreadable(offer.Value, "Steam does not know this offer");
            return null;
        }

        return new IncomingOffer(
            offer,
            SteamAccount.FromEither(found.AccountIdOther),
            found.State == ActiveState,
            found.IsOurOffer,
            found.ItemsToGive?.Count ?? 0,
            [.. (found.ItemsToReceive ?? []).Select(AssetId).OfType<long>()]);
    }

    public async Task<bool> AcceptAsync(IncomingOffer offer, CancellationToken cancellationToken = default)
    {
        if (await session.TryGetAsync(cancellationToken) is not { } credential)
        {
            logger.NoWebSession();
            return false;
        }

        var form = new Dictionary<string, object>
        {
            ["sessionid"] = credential.SessionId,
            ["serverid"] = 1,
            ["tradeofferid"] = offer.Id.Value,
            ["partner"] = offer.Partner.SteamId64,
            ["captcha"] = string.Empty,
        };

        AcceptOfferResponse response;
        try
        {
            // Steam refuses an accept whose Referer is not that offer's own page, the same way it guards a send.
            response = await community.Api.AcceptTradeOfferAsync(
                credential.Cookie, $"https://steamcommunity.com/tradeoffer/{offer.Id.Value}/", offer.Id.Value, form, cancellationToken);
        }
        catch (ApiException e)
        {
            logger.AcceptRejected(offer.Id.Value, e.StatusCode.ToString());
            return false;
        }

        // Only a trade id proves the items moved. Measured live 2026-10-03, Steam answered an accept with neither a trade
        // id nor strError and left the offer open, so the absence of an error is not success.
        if (response.TradeId is not { Length: > 0 } tradeId)
        {
            logger.AcceptRejected(offer.Id.Value, response.Error is { Length: > 0 } error
                ? error
                : $"no trade id; needs mobile confirmation: {response.NeedsMobileConfirmation}, needs email confirmation: {response.NeedsEmailConfirmation}");
            return false;
        }

        logger.Accepted(offer.Id.Value, offer.Partner.SteamId64, tradeId);
        return true;
    }

    // Steam quotes asset ids as strings, as it does everywhere a 64-bit id travels through JSON.
    private static long? AssetId(JsonElement item) =>
        item.TryGetProperty("assetid", out var id) && long.TryParse(id.GetString(), out var asset) ? asset : null;

    // Steam's own trade window posts this shape and accepts no other: version counts the assets plus one, and contextid
    // and assetid must be strings - sent as numbers the offer is created empty, with no error to say why.
    private static string Offer(IReadOnlyList<TradeOfferAsset> items) => JsonSerializer.Serialize(new
    {
        newversion = true,
        version = items.Count + 1,
        me = new
        {
            assets = items.Select(i => new
            {
                appid = i.AppId,
                contextid = i.ContextId.ToString(),
                amount = i.Amount,
                assetid = i.AssetId.ToString(),
            }),
            currency = Array.Empty<object>(),
            ready = false,
        },
        them = new { assets = Array.Empty<object>(), currency = Array.Empty<object>(), ready = false },
    });

    // The partner here is the 32-bit account id, not the steamid the form field carries - this is the one place the two
    // widths appear side by side, and Steam rejects the send outright if the Referer does not match a real offer page.
    private static string Referer(TradeOfferDraft draft) =>
        $"https://steamcommunity.com/tradeoffer/new/?partner={draft.Partner.AccountId}&token={Uri.EscapeDataString(draft.AccessToken)}";
}