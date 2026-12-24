using Microsoft.EntityFrameworkCore;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Infrastructure.Persistence;

public sealed class PurchaseLogStore(ClientDbContext db, ISettingsStore settings, IUiNotifier notifier) : IPurchaseLogStore
{
    private const int Cap = 500;

    public async Task AddAsync(PurchaseLog log, CancellationToken cancellationToken = default)
    {
        if (!PurchaseLog.IsMainActivity(log.Status) && !(await settings.GetAsync(cancellationToken)).VerboseActivity)
        {
            return;
        }

        db.PurchaseLogs.Add(log);
        await db.SaveChangesAsync(cancellationToken);
        await PruneAsync(cancellationToken);

        notifier.ActivityChanged();

        // The same two statuses on purpose: a filled buy and a sale both move a wallet *and* both feed the per-venue
        // totals on the Buying and Selling cards. Pushing the status only for a buy left the sales card waiting on its
        // 30s poll while the buys beside it updated at once.
        if (PurchaseLog.AffectsBalance(log.Status))
        {
            notifier.BalanceChanged();
            notifier.BotStatusChanged(db.ActiveOwner);
        }
    }

    private async Task PruneAsync(CancellationToken cancellationToken)
    {
        var excess = await db.PurchaseLogs.CountAsync(cancellationToken) - Cap;
        if (excess <= 0)
        {
            return;
        }

        var stale = await db.PurchaseLogs.OrderBy(p => p.Timestamp).ThenBy(p => p.Id).Take(excess).Select(p => p.Id).ToListAsync(cancellationToken);
        await db.PurchaseLogs.Where(p => stale.Contains(p.Id)).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PurchaseLog>> ListRecentAsync(int limit, CancellationToken cancellationToken = default) =>
        await db.PurchaseLogs.AsNoTracking().OrderByDescending(p => p.Timestamp).Take(limit).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<VenueDailyTotal>> TotalsSinceAsync(
        DateTimeOffset since, CancellationToken cancellationToken = default)
    {
        // Narrowed to the two money statuses and the four columns that matter before grouping runs in memory: a day's
        // rows are few, and expressing the per-status sums as one translatable query is not worth the fragility.
        var rows = await db.PurchaseLogs
            .AsNoTracking()
            .Where(p => p.Timestamp >= since
                && p.Operator != null
                && (p.Status == PurchaseStatus.Purchased || p.Status == PurchaseStatus.Sold))
            .Select(p => new { p.Operator, p.Currency, p.Status, p.Price })
            .ToListAsync(cancellationToken);

        return
        [
            .. rows
                .GroupBy(r => new { r.Operator, r.Currency })
                .Select(g => new VenueDailyTotal(
                    g.Key.Operator!.Value,
                    g.Key.Currency,
                    g.Count(r => r.Status == PurchaseStatus.Purchased),
                    g.Where(r => r.Status == PurchaseStatus.Purchased).Sum(r => r.Price),
                    g.Count(r => r.Status == PurchaseStatus.Sold),
                    g.Where(r => r.Status == PurchaseStatus.Sold).Sum(r => r.Price)))
                .OrderBy(t => t.Operator)
        ];
    }

    public Task<bool> HasFillAsync(OperatorId @operator, long externalId, CancellationToken cancellationToken = default) =>
        db.PurchaseLogs.AnyAsync(p => p.Operator == @operator && p.MarketItemId == externalId, cancellationToken);

    public async Task<IReadOnlyList<PurchaseLog>> ListPendingAsync(DateTimeOffset since, CancellationToken cancellationToken = default) =>
        await db.PurchaseLogs
            .Where(p => ((p.Status == PurchaseStatus.Purchased && p.Stage == null) || p.Status == PurchaseStatus.Unconfirmed) && p.Timestamp >= since)
            .ToListAsync(cancellationToken);

    public async Task UpdateAsync(PurchaseLog log, CancellationToken cancellationToken = default)
    {
        if (!db.PurchaseLogs.Local.Contains(log))
        {
            db.PurchaseLogs.Update(log);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}