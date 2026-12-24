using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Ports;

public interface ISellItemStore
{
    Task<IReadOnlyList<SellItem>> ListAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SellItem>> ListEnabledAsync(CancellationToken cancellationToken = default);

    Task<SellItem?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<SellItem?> FindAsync(ItemKey item, CancellationToken cancellationToken = default);

    Task AddAsync(SellItem item, CancellationToken cancellationToken = default);

    Task UpdateAsync(SellItem item, CancellationToken cancellationToken = default);

    Task RemoveAsync(Guid id, CancellationToken cancellationToken = default);

    Task<int> ClearAsync(CancellationToken cancellationToken = default);

    // One transaction: an import that fails halfway must leave the old list, not half of each.
    Task ReplaceAllAsync(IReadOnlyList<SellItem> items, CancellationToken cancellationToken = default);
}