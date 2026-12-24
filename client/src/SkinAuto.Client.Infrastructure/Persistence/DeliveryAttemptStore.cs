using Microsoft.EntityFrameworkCore;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Activity;

namespace SkinAuto.Client.Infrastructure.Persistence;

public sealed class DeliveryAttemptStore(ClientDbContext db) : IDeliveryAttemptStore
{
    public async Task<IReadOnlyList<DeliveryAttempt>> FindAsync(
        IReadOnlyList<long> assets, CancellationToken cancellationToken = default) =>
        await db.DeliveryAttempts.AsNoTracking().Where(d => assets.Contains(d.AssetId)).ToListAsync(cancellationToken);

    public async Task UpsertAsync(IReadOnlyList<DeliveryAttempt> attempts, CancellationToken cancellationToken = default)
    {
        var assets = attempts.Select(a => a.AssetId).ToList();
        var existing = await db.DeliveryAttempts
            .Where(d => assets.Contains(d.AssetId))
            .ToDictionaryAsync(d => d.AssetId, cancellationToken);

        foreach (var attempt in attempts)
        {
            if (existing.TryGetValue(attempt.AssetId, out var row))
            {
                row.TradeOfferId = attempt.TradeOfferId;
                row.SentAt = attempt.SentAt;
                row.Confirmed = attempt.Confirmed;
                row.RefusedAt = attempt.RefusedAt;
            }
            else
            {
                db.DeliveryAttempts.Add(attempt);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(IReadOnlyList<long> assets, CancellationToken cancellationToken = default) =>
        await RemoveAsync(db.DeliveryAttempts.Where(d => assets.Contains(d.AssetId)), cancellationToken);

    // Exactly one of the two timestamps is ever set on a row, so either being older than the cutoff dates the whole row.
    public async Task PruneAsync(DateTimeOffset before, CancellationToken cancellationToken = default) =>
        await RemoveAsync(db.DeliveryAttempts.Where(d => d.SentAt < before || d.RefusedAt < before), cancellationToken);

    private async Task RemoveAsync(IQueryable<DeliveryAttempt> query, CancellationToken cancellationToken)
    {
        var rows = await query.ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return;
        }

        db.DeliveryAttempts.RemoveRange(rows);
        await db.SaveChangesAsync(cancellationToken);
    }
}