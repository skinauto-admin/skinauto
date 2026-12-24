using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Bot.Coordinators;

// The snipe sweep. It existed ungated while the only snipeable venue was feed-driven and this loop had nothing to do; a
// venue that has to poll for other people's listings makes every item here cost a request, so each one now waits for its
// own turn at its venue's interval - the same bookkeeping the bid sweep uses, for the same reason.
public sealed class OperatorScanner(
    IBotState botState,
    IBuyItemStore watchItems,
    IOperatorRegistry operators,
    OperatorConfigs configs,
    ItemRefreshSchedule schedule,
    BuyCoordinator coordinator,
    ILogger<OperatorScanner> logger)
{
    public async Task ScanAsync(CancellationToken cancellationToken = default)
    {
        if (!botState.Current.Buying)
        {
            return;
        }

        var snipeable = (await watchItems.ListEnabledAsync(cancellationToken)).Where(i => i.SnipeEnabled).ToList();
        var due = await DueAsync(snipeable, cancellationToken);
        logger.ScanStart(due.Count);
        foreach (var item in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                // Marked before the attempt, not after: an item that throws every time must not be retried on every
                // tick while the rest of the list waits behind it.
                schedule.MarkQuoted(RefreshPurpose.Snipe, item.ToKey());
                await coordinator.EvaluateAsync(item, null, cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // One item failing (rate limit, item gone) must not stop the scan.
                logger.ItemFailed(item.MarketHashName, e);
            }
        }
    }

    // Per venue, because the interval is the venue's: a 10-second market must not be dragged to a 20-second one's pace,
    // which is the whole reason the bid sweep grew due times in the first place.
    private async Task<IReadOnlyList<BuyItem>> DueAsync(List<BuyItem> snipeable, CancellationToken cancellationToken)
    {
        var due = new List<BuyItem>();
        foreach (var group in snipeable.GroupBy(i => i.Operator))
        {
            if (!Snipes(group.Key))
            {
                continue;
            }

            var config = await configs.ForAsync(operators.Get(group.Key), cancellationToken);
            if (!config.Enabled)
            {
                continue;
            }

            due.AddRange(schedule.Due(RefreshPurpose.Snipe, group, i => i.ToKey(), config.PollInterval));
        }

        return due;
    }

    // A venue that cannot buy now, or says it cannot snipe, would spend a quote per item on a decision it can never act
    // on - so the sweep skips it rather than discovering that one item at a time.
    private bool Snipes(OperatorId id)
    {
        var venue = operators.Get(id);
        return venue is IOperatorBuying && venue.Rules.SupportsSnipe;
    }
}