using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Ports;

public interface IBuyItemStore
{
    Task<IReadOnlyList<BuyItem>> ListAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BuyItem>> ListEnabledAsync(CancellationToken cancellationToken = default);

    // Every rule watching this exact item on this exact venue: several rules may target one item, and SelectActive
    // elects which of them drives the order.
    Task<IReadOnlyList<BuyItem>> FindCandidatesAsync(ItemKey item, CancellationToken cancellationToken = default);

    Task<BuyItem?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    // Every rule for this item, active or not - a rule a fill has just used up is inactive and still the one it belongs to.
    Task<IReadOnlyList<BuyItem>> FindAllForAsync(ItemKey item, CancellationToken cancellationToken = default);

    Task AddAsync(BuyItem item, CancellationToken cancellationToken = default);

    Task UpdateAsync(BuyItem item, CancellationToken cancellationToken = default);

    Task RemoveAsync(Guid id, CancellationToken cancellationToken = default);

    Task<int> ClearAsync(CancellationToken cancellationToken = default);

    // One transaction: an import that fails halfway must leave the old list, not half of each.
    Task ReplaceAllAsync(IReadOnlyList<BuyItem> items, CancellationToken cancellationToken = default);
}