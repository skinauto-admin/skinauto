using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Sending;

// Hands sold items over. The confirmation engine could only ever approve an offer that already existed; in p2p none does,
// so a sale sat at the venue until it expired into a refund and a penalty with nothing in the log to say why.
public sealed class DeliveryCoordinator(
    ISteamConfirmations confirmations,
    ISteamTradeOffers offers,
    IOperatorRegistry operators,
    IConfirmationSendPolicy policy,
    ITradeLogStore log,
    TradeNotifier notifier,
    OutstandingDeliveries outstanding,
    SelfHandledConfirmations selfHandled,
    ILogger<DeliveryCoordinator> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        // Deliberately not gated on ISteamConfirmations.IsReadyAsync. Sending needs only a Steam web session - the
        // identity secret exists to *confirm* on the user's behalf, and Steam raises the mobile confirmation either way,
        // approvable in the Steam app. Gating the send on our own authenticator link therefore stopped deliveries that
        // would have completed by hand, which is the worse failure: the sale is already made and the venue is waiting.
        // ConfirmOwnAsync still gives up quietly when it cannot confirm, and records that the user has to.
        foreach (var venue in operators.All.OfType<IOperatorHandover>())
        {
            await DeliverVenueAsync(venue, cancellationToken);
        }
    }

    // A venue that cannot answer contributes nothing instead of taking the cycle down with it, matching how the
    // confirmation engine degrades: one venue's broken reply must not strand another's sales.
    private async Task DeliverVenueAsync(IOperatorHandover venue, CancellationToken cancellationToken)
    {
        var id = (venue as IOperator)?.Id;
        IReadOnlyList<PendingHandover> pending;
        try
        {
            pending = await venue.GetPendingHandoversAsync(cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.HandoversUnavailable(id, e);
            return;
        }

        foreach (var handover in pending)
        {
            // One sale's delivery cannot be allowed to end the cycle. Cancelling a stale offer, writing the log row and
            // raising the notification all reach outside this class, and Steam refuses a cancel routinely - most often
            // because the buyer just accepted. Uncaught, that throw skips every remaining handover *and* the
            // confirmation pass that runs after this one, which is the time-critical half.
            try
            {
                await DeliverAsync(venue, id, handover, cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.DeliveryFailed(id, handover.Draft.Partner.SteamId64, e);
            }
        }
    }

    private async Task DeliverAsync(
        IOperatorHandover venue,
        OperatorId? id,
        PendingHandover handover,
        CancellationToken cancellationToken)
    {
        var draft = handover.Draft;
        if (policy.DryRun)
        {
            logger.WouldDeliver(id, draft.Partner.SteamId64, draft.Items.Count);
            return;
        }

        // The venue lists a sold item until it actually moves, not until an offer exists - so "still pending" is not
        // permission to send again. Without this check every poll cycle mints another offer for the same asset.
        // Defensive: the TM adapter drops a template with no assets, but the port allows one, and an unguarded index here
        // would throw and take the rest of the venue's delivery queue down with it.
        if (draft.Items.Count == 0)
        {
            logger.EmptyHandover(id, draft.Partner.SteamId64);
            return;
        }

        var assets = draft.Items.Select(i => i.AssetId).ToList();
        var now = DateTimeOffset.UtcNow;

        // Steam refuses a send for standing reasons far more often than transient ones, and the venue keeps listing the sale
        // either way - so retrying every cycle just repeats the notification the user already acted on.
        if (await outstanding.RefusedRecentlyAsync(assets, now, cancellationToken))
        {
            logger.DeliveryCoolingDown(id, assets[0]);
            return;
        }

        if (await outstanding.FindAsync(assets, cancellationToken) is { } live)
        {
            if (live.IsStale(now))
            {
                // Cancelled before replacing it, and only replaced if the cancel took: a refused cancel usually means the
                // buyer just accepted, and sending anyway would leave them holding two offers for one item.
                logger.ReplacingStaleOffer(id, assets[0], live.Offer.Value);
                if (!await offers.CancelAsync(live.Offer, cancellationToken))
                {
                    logger.StaleOfferNotCancelled(id, live.Offer.Value);
                    return;
                }

                await outstanding.ForgetAsync(assets, cancellationToken);
            }
            else if (live.Confirmed)
            {
                logger.AlreadyOffered(id, assets[0], live.Offer.Value);
                return;
            }
            else
            {
                // Sent but not yet confirmed - Steam can lag its own confirmation list. Retry the confirmation instead of
                // sending a second offer, which is the whole point of remembering the asset.
                await ConfirmOwnAsync(assets, live.Offer, id, draft, cancellationToken);
                return;
            }
        }

        // Only until the offer_created row exists: from then on the row is what tells the confirmation poll this offer is
        // ours, and the ack below waits on the venue - a rate-limited one would hold every unmatched confirmation back.
        TradeOfferSendResult? result;
        using (selfHandled.Writing())
        {
            try
            {
                result = await offers.SendAsync(draft, cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Whatever reaches here is a send that got no answer at all - a socket, a timeout, a parse. Recoverable on
                // the next cycle, so it is logged and left alone: backing off or writing a failed row would treat a dropped
                // connection as a standing refusal. A refusal Steam actually stated arrives below as a Rejected result
                // instead, because the Steam adapter turns an answered error into one rather than letting it throw.
                logger.SendFailed(id, draft.Partner.SteamId64, e);
                return;
            }

            if (result?.Offer is { } sent)
            {
                await outstanding.RememberAsync(assets, sent, now, cancellationToken);
                await log.UpsertAsync(Entry(sent, id, draft, TradeStatus.OfferCreated), cancellationToken);
            }
        }

        // Null is a missing Steam session, not a refusal - the next cycle retries once the session is back, and writing a
        // failed row here would bury a recoverable state in the user's activity log.
        if (result is null)
        {
            return;
        }

        if (result.Offer is not { } offer)
        {
            // A notification is gone the moment it is dismissed, and Steam refuses for standing reasons the user has to
            // act on. The row is what stays on screen until they do.
            await outstanding.RememberRefusalAsync(assets, now, cancellationToken);
            logger.DeliveryRejected(id, draft.Partner.SteamId64, result.Error);
            await log.UpsertAsync(Refused(assets[0], id, draft, result.Error), cancellationToken);
            await notifier.DeliveryFailedAsync(result.Error, cancellationToken);
            return;
        }

        // The refusal row stands in for "this copy has no offer at all", so a real offer id retires it. Left behind it
        // would sit in the log as a permanent failure beside the successful delivery of the very same sale. Keyed per
        // asset and cleared per asset: a retry may come back under a differently grouped template.
        await log.DeleteAsync([.. assets.Select(RefusalKey)], cancellationToken);

        // Acked after the row is written, and never allowed to fail the delivery: the item is already promised to the
        // buyer at this point, so a refused ack is bookkeeping to retry, not a reason to treat the send as undone.
        try
        {
            await venue.AckHandoverAsync(offer, handover.OperatorRef, cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.AckFailed(id, offer.Value, e);
        }

        logger.Delivered(id, offer.Value, draft.Items.Count, result.NeedsConfirmation);

        if (result.NeedsConfirmation)
        {
            await ConfirmOwnAsync(assets, offer, id, draft, cancellationToken);
        }
        else
        {
            await outstanding.MarkConfirmedAsync(assets, cancellationToken);
        }
    }

    // Confirmed here rather than left to the confirmation engine. That engine matches creator_id against the ids the venue
    // reports in its trade list, and for a p2p offer the venue reports trade_id 0 - it never learns the id of an offer we
    // created - so the match could not succeed and every delivery was filed for manual review instead.
    //
    // Steam handed this id back in the response to our own send, which is a stronger claim than any after-the-fact match:
    // creator_id == that id identifies our offer exactly. Claimed first so the five-second poller leaves it alone.
    private async Task ConfirmOwnAsync(
        IReadOnlyList<long> assets,
        TradeOfferId offer,
        OperatorId? id,
        TradeOfferDraft draft,
        CancellationToken cancellationToken)
    {
        selfHandled.Claim(offer.Value);
        try
        {
            if (await confirmations.FetchPendingAsync(cancellationToken) is not { } pending)
            {
                // No authenticator linked here, or the list is briefly unreadable. Either way the offer is out and only
                // the user's phone can approve it, so the row has to say so - left at offer_created it reads as though
                // the bot were still working on it. AwaitsSteam covers this status, so the stale sweep keeps watching it.
                // Status only. The row was written at offer_created and a previous pass may already have enriched it from
                // Steam's own confirmation - re-upserting the whole entry would put the placeholder headline back.
                await log.SetStatusAsync(offer.Value, TradeStatus.AwaitingConfirm, cancellationToken);
                logger.ConfirmationsUnavailable(id, offer.Value);
                return;
            }

            if (pending.FirstOrDefault(c => string.Equals(c.CreatorId, offer.Value, StringComparison.Ordinal)) is not { } conf)
            {
                // Not an error yet: Steam can lag its own confirmation list by a moment. The row stays offer_created and the
                // asset stays remembered, so the next cycle retries this instead of sending a second offer.
                logger.ConfirmationNotPendingYet(id, offer.Value);
                return;
            }

            var confirmed = await confirmations.ConfirmAsync(conf, cancellationToken);
            if (confirmed)
            {
                await outstanding.MarkConfirmedAsync(assets, cancellationToken);
            }

            await log.UpsertAsync(
                Entry(offer, id, draft, confirmed ? TradeStatus.Confirmed : TradeStatus.Failed, TradeResolution.Auto, conf),
                cancellationToken);
            logger.DeliveryConfirmed(id, offer.Value, confirmed);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.ConfirmOwnFailed(id, offer.Value, e);
        }
        finally
        {
            selfHandled.Release(offer.Value);
        }
    }

    private static string? Detail(PendingConfirmation? confirmation) =>
        confirmation?.Summary is { Count: > 0 } summary ? string.Join(", ", summary) : null;

    private static string RefusalKey(long asset) => $"delivery:{asset}";

    // Resolution stays null while the row is only offer_created, and becomes Auto once we confirm the offer ourselves.
    // Direction is always out - this path only ever gives items away.
    // Keyed by the asset rather than an offer id, because the whole point is that no offer exists: a second refusal for
    // the same copy updates this row instead of stacking another one beside it.
    private static TradeLog Refused(long asset, OperatorId? id, TradeOfferDraft draft, string? error) => new()
    {
        TradeOfferId = RefusalKey(asset),
        Kind = ConfirmationKind.Trade,
        Headline = "Couldn't deliver a sold item",
        Summary = error is { Length: > 0 } ? error : "Steam refused the offer.",
        Partner = draft.Partner.SteamId64.ToString(),
        Direction = TradeDirection.Out.ToString().ToLowerInvariant(),
        Operator = id,
        Status = TradeStatus.Failed,
        UpdatedAt = DateTimeOffset.UtcNow,
    };

    // Steam's own wording for the confirmation once we have it - the partner's persona and "you will give up ..." name
    // the trade far better than a count and a steam id, and its icon is the partner's avatar. The item names exist only
    // here: a draft carries asset ids, so this text cannot be composed from what we sent. Both writes key the same
    // TradeOfferId, so the richer one replaces the placeholder in place rather than adding a row, and nothing about
    // confirming changes - the confirmation is already fetched and already claimed by the time this runs.
    private static TradeLog Entry(
        TradeOfferId offer,
        OperatorId? id,
        TradeOfferDraft draft,
        string status,
        string? resolution = null,
        PendingConfirmation? confirmation = null) => new()
        {
            TradeOfferId = offer.Value,
            Kind = ConfirmationKind.Trade,
            Headline = confirmation?.Headline ?? "Delivering a sold item",
            Summary = Detail(confirmation) ?? $"{draft.Items.Count} item(s) to {draft.Partner.SteamId64}",
            Icon = confirmation?.Icon,
            Partner = draft.Partner.SteamId64.ToString(),
            Direction = TradeDirection.Out.ToString().ToLowerInvariant(),
            Operator = id,
            Status = status,
            Resolution = resolution,
            UpdatedAt = DateTimeOffset.UtcNow,
        };
}