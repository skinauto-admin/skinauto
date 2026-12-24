using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain.Activity;

namespace SkinAuto.Client.Application.Sending;

public sealed class ConfirmationCoordinator(
    ISteamConfirmations confirmations,
    IOperatorRegistry operators,
    IConfirmationSendPolicy policy,
    ITradeLogStore log,
    TradeNotifier notifier,
    SelfHandledConfirmations selfHandled,
    ILogger<ConfirmationCoordinator> logger)
{
    // Only a backstop now: whether a confirmation can still be the bot's own is known exactly (SelfHandledConfirmations,
    // the delivery rows), and this just stops back-to-back writes or a stalled delivery from deferring one indefinitely.
    // A minute is three delivery passes, which is what a delivery needs when Steam lags its own confirmation list.
    private static readonly TimeSpan HoldAtTheLatest = TimeSpan.FromMinutes(1);

    // A venue answers in well under a second when healthy. Rate-limited, its client retries behind a 25s timeout, and the
    // whole cycle - every profile's confirmations, the user's manual purchases included - used to wait on it.
    private static readonly TimeSpan ExpectedTradesTimeout = TimeSpan.FromSeconds(10);

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        if (!await confirmations.IsReadyAsync(cancellationToken))
        {
            return;
        }

        var listedAt = DateTimeOffset.UtcNow;
        if (await confirmations.FetchPendingAsync(cancellationToken) is not { } fetched)
        {
            logger.ListUnavailable();
            return;
        }

        // A confirmation an adapter asked Steam for and is confirming itself is not "unmatched": it is in flight. Filing
        // it for review would ask the user to vouch for an order the bot placed seconds ago.
        //
        // Matched on either id, because which one the adapter can claim depends on the write. A buy order's confirmation
        // id comes back in the response body; a listing's does not exist there at all and is reachable only through its
        // creator id, which is the listing id - so that is what the sell path claims.
        var pending = fetched
            .Where(c => !selfHandled.IsClaimed(c.Id) && !selfHandled.IsClaimed(c.CreatorId))
            .ToList();

        var known = (await log.ListAsync(cancellationToken)).ToDictionary(t => t.TradeOfferId);
        var now = DateTimeOffset.UtcNow;

        await ExpireVanishedAsync(pending, known.Values, now, cancellationToken);

        if (pending.Count == 0)
        {
            return;
        }

        // Only a trade confirmation can match a venue's expected trade, so with none pending there is nothing to ask for.
        var expected = pending.Any(c => SteamConfirmationType.ToKind(c) == ConfirmationKind.Trade)
            ? (await Task.WhenAll(operators.All.Select(venue => ExpectedAsync(venue, cancellationToken)))).SelectMany(t => t).ToList()
            : [];
        logger.Matching(
            string.Join(", ", pending.Select(c => $"{c.Type}:{c.CreatorId}")),
            string.Join(", ", expected.Select(t => $"{t.Operator}:{t.Direction}:{t.TradeOfferId}")));

        foreach (var decision in TradeVerifier.Verify(pending, expected))
        {
            await HandleAsync(decision, known, listedAt, now, cancellationToken);
        }
    }

    // A venue that cannot answer contributes no expected trades instead of taking the cycle down with it: Steam's
    // confirmations have nothing to do with whether market.csgo.com's reply can be parsed, and a throw here used to
    // strand every one of them unseen. Degrading is fail-closed - with no match the trade is held for review, which is
    // the same path a missing API key already takes, never auto-confirmed.
    private async Task<IReadOnlyList<ExpectedTrade>> ExpectedAsync(IOperator venue, CancellationToken cancellationToken)
    {
        if (venue is not IOperatorTrades trades)
        {
            return [];
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ExpectedTradesTimeout);
        try
        {
            return await trades.GetExpectedTradesAsync(timeout.Token);
        }
        catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.ExpectedTradesUnavailable(venue.Id, e);
            return [];
        }
    }

    // Re-fetches to recover the nonce, then allows or denies. Null when Steam no longer lists the confirmation.
    public async Task<bool?> ResolveHeldAsync(string tradeOfferId, bool allow, CancellationToken cancellationToken = default)
    {
        if (await confirmations.FetchPendingAsync(cancellationToken) is not { } pending)
        {
            logger.ListUnavailable();
            return null;
        }

        var conf = pending.FirstOrDefault(c => c.CreatorId == tradeOfferId && SteamConfirmationType.ToKind(c) is not null);
        if (conf is null)
        {
            // Retire now, so the row leaves the review list along with the error the user is about to see.
            await ExpireVanishedAsync(pending, await log.ListAsync(cancellationToken), DateTimeOffset.UtcNow, cancellationToken);
            return null;
        }

        var accepted = allow
            ? await confirmations.ConfirmAsync(conf, cancellationToken)
            : await confirmations.DenyAsync(conf, cancellationToken);

        var existing = (await log.ListAsync(cancellationToken)).FirstOrDefault(t => t.TradeOfferId == tradeOfferId);
        var status = Status(accepted, allow);
        await log.UpsertAsync(new TradeLog
        {
            TradeOfferId = tradeOfferId,
            Kind = existing?.Kind ?? SteamConfirmationType.ToKind(conf),
            // Steam's wording wins for the three display fields, unlike the columns below it: a row we wrote ourselves
            // while sending carries a placeholder headline, and preferring it here is what kept the partner's avatar and
            // the "you will give up ..." line off our own deliveries. The match columns still prefer ours - those we know
            // better than Steam does.
            Headline = conf.Headline ?? existing?.Headline,
            Summary = Detail(conf) ?? existing?.Summary,
            Icon = conf.Icon ?? existing?.Icon,
            Partner = existing?.Partner,
            Direction = existing?.Direction,
            Operator = existing?.Operator,
            Status = status,
            Resolution = TradeResolution.Manual,
            UpdatedAt = DateTimeOffset.UtcNow,
        }, cancellationToken);

        return accepted;
    }

    private async Task ExpireVanishedAsync(
        IReadOnlyList<PendingConfirmation> pending,
        IEnumerable<TradeLog> known,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var live = pending.Select(c => c.CreatorId).ToHashSet(StringComparer.Ordinal);
        foreach (var stale in known.Where(t => TradeStatus.AwaitsSteam(t.Status) && !live.Contains(t.TradeOfferId)).ToList())
        {
            logger.Retired(stale.TradeOfferId);
            stale.Status = TradeStatus.Expired;
            stale.UpdatedAt = now;
            await log.UpsertAsync(stale, cancellationToken);
        }
    }

    private static string? Detail(PendingConfirmation confirmation) =>
        confirmation.Summary is { Count: > 0 } summary ? string.Join(", ", summary) : null;

    private static string Status(bool accepted, bool allow)
    {
        if (!accepted)
        {
            return TradeStatus.Failed;
        }

        return allow ? TradeStatus.Confirmed : TradeStatus.Cancelled;
    }

    private async Task HandleAsync(
        ConfirmationDecision decision,
        IReadOnlyDictionary<string, TradeLog> known,
        DateTimeOffset listedAt,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!decision.Allowed)
        {
            known.TryGetValue(decision.Confirmation.CreatorId, out var row);

            // Answered in the app, and Steam has not dropped it yet. Holding it again would re-notify about a decision
            // the user already made.
            if (row is { IsSettledByUser: true })
            {
                return;
            }

            // Holding the bot's own confirmation would notify the user about it and then retire the row once the adapter
            // confirms it. Two ways it can still be ours: it is a p2p delivery we sent - the venue never reports those
            // offer ids, so they never match, and the delivery pass confirms them itself on its own slower cadence - or
            // an adapter is or was mid-write around this list (it creates the confirmation before it can claim it).
            // Both are bounded: past the backstop it reaches the user, as it would if the delivery stalled for good.
            // No creation_time means no way to bound it, so it is held as it always was.
            var overdue = decision.Confirmation.CreatedAt is not { } created || now - created >= HoldAtTheLatest;
            if (!overdue && row?.Status is TradeStatus.OfferCreated or TradeStatus.AwaitingConfirm)
            {
                logger.LeftForDelivery(decision.Confirmation.CreatorId);
                return;
            }

            if (!overdue && !selfHandled.IsQuietSince(listedAt))
            {
                logger.MayStillBeOwn(decision.Confirmation.CreatorId, decision.Confirmation.Type);
                return;
            }

            await log.UpsertAsync(Entry(decision, TradeStatus.UnmatchedHeld, resolution: null, now), cancellationToken);

            if (!known.TryGetValue(decision.Confirmation.CreatorId, out var existing) || existing.Status != TradeStatus.UnmatchedHeld)
            {
                logger.Held(decision.Confirmation.CreatorId, decision.Kind, decision.Confirmation.Type, decision.Confirmation.Headline);
                await notifier.HeldForReviewAsync(decision.Kind, cancellationToken);
            }

            return;
        }

        if (policy.DryRun)
        {
            await log.UpsertAsync(Entry(decision, TradeStatus.AwaitingConfirm, TradeResolution.Auto, now), cancellationToken);
            return;
        }

        try
        {
            var confirmed = await confirmations.ConfirmAsync(decision.Confirmation, cancellationToken);
            await log.UpsertAsync(Entry(decision, confirmed ? TradeStatus.Confirmed : TradeStatus.Failed, TradeResolution.Auto, now), cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.ConfirmFailed(decision.Confirmation.CreatorId, e);
            await log.UpsertAsync(Entry(decision, TradeStatus.Failed, TradeResolution.Auto, now), cancellationToken);
        }
    }

    private static TradeLog Entry(ConfirmationDecision decision, string status, string? resolution, DateTimeOffset now) => new()
    {
        TradeOfferId = decision.Confirmation.CreatorId,
        Kind = decision.Kind,
        Headline = decision.Confirmation.Headline,
        Summary = Detail(decision.Confirmation),
        Icon = decision.Confirmation.Icon,
        Partner = decision.Match?.BotId,
        Direction = decision.Match is { } m ? m.Direction.ToString().ToLowerInvariant() : null,
        Operator = decision.Match?.Operator,
        Status = status,
        Resolution = resolution,
        UpdatedAt = now,
    };
}