using Microsoft.EntityFrameworkCore;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Infrastructure.Persistence;

public sealed class SellItemStore(ClientDbContext db, IUiNotifier notifier) : ISellItemStore
{
    public async Task<IReadOnlyList<SellItem>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.SellItems.AsNoTracking().OrderBy(s => s.Name).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SellItem>> ListEnabledAsync(CancellationToken cancellationToken = default) =>
        await db.SellItems.AsNoTracking().Where(SellItem.ActivePredicate).ToListAsync(cancellationToken);

    public async Task<SellItem?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        await db.SellItems.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<SellItem?> FindAsync(ItemKey item, CancellationToken cancellationToken = default) =>
        await db.SellItems.FirstOrDefaultAsync(
            s => s.Operator == item.Operator && s.MarketHashName == item.MarketHashName && s.OperatorRef == item.OperatorRef,
            cancellationToken);

    public async Task AddAsync(SellItem item, CancellationToken cancellationToken = default)
    {
        db.SellItems.Add(item);
        await db.SaveChangesAsync(cancellationToken);
        notifier.SellItemsChanged(db.ActiveOwner);
    }

    public async Task UpdateAsync(SellItem item, CancellationToken cancellationToken = default)
    {
        if (!db.SellItems.Local.Contains(item))
        {
            db.SellItems.Update(item);
        }

        await db.SaveChangesAsync(cancellationToken);
        notifier.SellItemsChanged(db.ActiveOwner);
    }

    public async Task RemoveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var item = await db.SellItems.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (item != null)
        {
            db.SellItems.Remove(item);
            await db.SaveChangesAsync(cancellationToken);
            notifier.SellItemsChanged(db.ActiveOwner);
        }
    }

    public async Task<int> ClearAsync(CancellationToken cancellationToken = default)
    {
        var cleared = await db.SellItems.ExecuteDeleteAsync(cancellationToken);
        notifier.SellItemsChanged(db.ActiveOwner);
        return cleared;
    }

    public async Task ReplaceAllAsync(IReadOnlyList<SellItem> items, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.SellItems.ExecuteDeleteAsync(cancellationToken);
        db.SellItems.AddRange(items);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        notifier.SellItemsChanged(db.ActiveOwner);
    }
}