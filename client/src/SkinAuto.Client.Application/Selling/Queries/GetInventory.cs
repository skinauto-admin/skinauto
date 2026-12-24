using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Selling.Queries;

public sealed record InventoryGroupView(
    OperatorId Operator, string? OperatorRef, string MarketHashName, int Count, int Locked, ItemPresentation? Presentation);

public sealed class GetInventoryHandler(
    IOperatorRegistry operators, ItemPresenter presenter, InventoryRefreshThrottle throttle, ILogger<GetInventoryHandler> logger)
{
    public async Task<IReadOnlyList<InventoryGroupView>> HandleAsync(
        OperatorId? @operator = null, bool refresh = false, bool force = false, CancellationToken cancellationToken = default)
    {
        // A filtered read touches only the venue asked for, so a per-venue picker does not fan out to every venue's
        // network read behind one tab.
        var venues = operators.All
            .Where(v => v is IOperatorInventory && (@operator is not { } wanted || v.Id == wanted))
            .ToList();

        // Concurrently, because these are independent hosts behind independent rate limiters and the caller cannot
        // paint anything until the slowest returns. Read serially, Steam's paged per-appid walk held the whole sell
        // dialog - venue tabs included - hostage for as long as it took, which read as "market.com is broken".
        var reads = await Task.WhenAll(venues.Select(v => ReadAsync(v, refresh, force, cancellationToken)));
        return [.. reads.SelectMany(groups => groups)];
    }

    private async Task<IReadOnlyList<InventoryGroupView>> ReadAsync(
        IOperator venue, bool refresh, bool force, CancellationToken cancellationToken)
    {
        var stock = (IOperatorInventory)venue;

        IReadOnlyList<InventoryItem> items;
        try
        {
            // Throttled so that opening the dialog repeatedly does not re-hit the venue's paged, rate-limited
            // re-read; on Steam the refresh is a no-op anyway, and a failed refresh falls through to the read below.
            if (refresh && throttle.ShouldRefresh(venue.Id, force))
            {
                try
                {
                    await stock.RefreshAllInventoryAsync(cancellationToken);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // A stale read is better than no read: fall through to whatever the venue last cached.
                    logger.InventoryRefreshFailed(venue.Id, e);
                }
            }

            items = await stock.GetAllInventoryAsync(cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // One venue failing must not empty the picker for the others, but it has to be said out loud: silently
            // dropping a venue is indistinguishable from the user owning nothing there.
            logger.InventoryReadFailed(venue.Id, e);
            return [];
        }

        // Locked copies stay in the list, counted: dropping them made an owned-but-held item look like one the user
        // did not own, which is the reading a sell rule then appears to contradict.
        var groups = items
            .GroupBy(i => (i.OperatorRef, i.MarketHashName))
            .Select(grp => new InventoryGroupView(
                venue.Id,
                grp.Key.OperatorRef,
                grp.Key.MarketHashName,
                grp.Count(),
                grp.Count(i => i.Locked),
                presenter.For(venue.Id, new ItemRef(grp.Key.MarketHashName, null, grp.Key.OperatorRef))))
            .ToList();

        logger.InventoryRead(venue.Id, items.Count, groups.Count, items.Count(i => i.Locked), refresh);

        return groups;
    }
}