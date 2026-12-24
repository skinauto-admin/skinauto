using Microsoft.EntityFrameworkCore;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Activity;

namespace SkinAuto.Client.Infrastructure.Persistence;

public sealed class TradeLogStore(ClientDbContext db, IUiNotifier notifier) : ITradeLogStore
{
    public async Task UpsertAsync(TradeLog log, CancellationToken cancellationToken = default)
    {
        var existing = await db.TradeLogs.FirstOrDefaultAsync(t => t.TradeOfferId == log.TradeOfferId, cancellationToken);

        // The user's answer is final. A poll cycle that listed the confirmation before the user approved it, then sat on a
        // slow venue lookup, used to land after the approval and file it back as held - and the next cycle, no longer
        // seeing it on Steam, marked the purchase the user had just made as expired.
        if (existing is { IsSettledByUser: true } && log.Resolution != TradeResolution.Manual)
        {
            return;
        }

        if (existing is null)
        {
            db.TradeLogs.Add(log);
        }
        else
        {
            existing.Kind = log.Kind;
            existing.Headline = log.Headline;
            existing.Summary = log.Summary;
            existing.Icon = log.Icon;
            existing.Partner = log.Partner;
            existing.Direction = log.Direction;
            existing.Operator = log.Operator;
            existing.Status = log.Status;
            existing.Resolution = log.Resolution;
            existing.UpdatedAt = log.UpdatedAt;
        }

        await db.SaveChangesAsync(cancellationToken);
        notifier.ActivityChanged();
    }

    public async Task SetStatusAsync(string tradeOfferId, string status, CancellationToken cancellationToken = default)
    {
        if (await db.TradeLogs.FirstOrDefaultAsync(t => t.TradeOfferId == tradeOfferId, cancellationToken) is not { IsSettledByUser: false } row)
        {
            return;
        }

        row.Status = status;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        notifier.ActivityChanged();
    }

    public async Task DeleteAsync(IReadOnlyList<string> tradeOfferIds, CancellationToken cancellationToken = default)
    {
        var rows = await db.TradeLogs.Where(t => tradeOfferIds.Contains(t.TradeOfferId)).ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return;
        }

        db.TradeLogs.RemoveRange(rows);
        await db.SaveChangesAsync(cancellationToken);
        notifier.ActivityChanged();
    }

    public async Task<IReadOnlyList<TradeLog>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.TradeLogs.AsNoTracking().OrderByDescending(t => t.UpdatedAt).ToListAsync(cancellationToken);
}