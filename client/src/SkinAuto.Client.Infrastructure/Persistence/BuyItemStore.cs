using Microsoft.EntityFrameworkCore;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Infrastructure.Persistence;

public sealed class BuyItemStore(ClientDbContext db, IUiNotifier notifier) : IBuyItemStore
{
    public async Task<IReadOnlyList<BuyItem>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.BuyItems.AsNoTracking().OrderBy(w => w.Name).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BuyItem>> ListEnabledAsync(CancellationToken cancellationToken = default) =>
        await db.BuyItems.AsNoTracking().Where(BuyItem.ActivePredicate).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BuyItem>> FindCandidatesAsync(ItemKey item, CancellationToken cancellationToken = default) =>
        await db.BuyItems
            .Where(BuyItem.ActivePredicate)
            .Where(w => w.Operator == item.Operator && w.MarketHashName == item.MarketHashName && w.OperatorRef == item.OperatorRef)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BuyItem>> FindAllForAsync(ItemKey item, CancellationToken cancellationToken = default) =>
        [.. (await db.BuyItems
            .Where(w => w.Operator == item.Operator && w.MarketHashName == item.MarketHashName && w.OperatorRef == item.OperatorRef)
            .ToListAsync(cancellationToken))
            .OrderBy(w => w.ActiveSince).ThenBy(w => w.Id)];

    public async Task<BuyItem?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        await db.BuyItems.FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

    public async Task AddAsync(BuyItem item, CancellationToken cancellationToken = default)
    {
        db.BuyItems.Add(item);
        await db.SaveChangesAsync(cancellationToken);
        notifier.BuyItemsChanged(db.ActiveOwner);
    }

    public async Task UpdateAsync(BuyItem item, CancellationToken cancellationToken = default)
    {
        if (!db.BuyItems.Local.Contains(item))
        {
            db.BuyItems.Update(item);
        }

        await db.SaveChangesAsync(cancellationToken);
        notifier.BuyItemsChanged(db.ActiveOwner);
    }

    public async Task RemoveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var item = await db.BuyItems.FirstOrDefaultAsync(w => w.Id == id, cancellationToken);
        if (item != null)
        {
            db.BuyItems.Remove(item);
            await db.SaveChangesAsync(cancellationToken);
            notifier.BuyItemsChanged(db.ActiveOwner);
        }
    }

    public async Task<int> ClearAsync(CancellationToken cancellationToken = default)
    {
        var cleared = await db.BuyItems.ExecuteDeleteAsync(cancellationToken);
        notifier.BuyItemsChanged(db.ActiveOwner);
        return cleared;
    }

    public async Task ReplaceAllAsync(IReadOnlyList<BuyItem> items, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BuyItems.ExecuteDeleteAsync(cancellationToken);
        db.BuyItems.AddRange(items);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        notifier.BuyItemsChanged(db.ActiveOwner);
    }
}