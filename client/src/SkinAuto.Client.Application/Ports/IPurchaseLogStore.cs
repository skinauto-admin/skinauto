using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Ports;

public interface IPurchaseLogStore
{
    Task AddAsync(PurchaseLog log, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PurchaseLog>> ListRecentAsync(int limit, CancellationToken cancellationToken = default);

    // What each venue bought and sold in the period, for the Buying and Selling stat cards.
    Task<IReadOnlyList<VenueDailyTotal>> TotalsSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default);

    // Scoped to the operator: two venues can hand out the same numeric item id, and an unscoped check would drop a
    // genuine fill on one venue because the other had already recorded that number.
    Task<bool> HasFillAsync(OperatorId @operator, long externalId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PurchaseLog>> ListPendingAsync(DateTimeOffset since, CancellationToken cancellationToken = default);

    Task UpdateAsync(PurchaseLog log, CancellationToken cancellationToken = default);
}

// One row per venue *and currency*, never a cross-venue total: each wallet is denominated in its own currency and
// adding them would invent a rate. Currency is nullable because rows written before it was stamped carry none.
public sealed record VenueDailyTotal(
    OperatorId Operator,
    Currency? Currency,
    int Purchases,
    decimal Spent,
    int Sales,
    decimal Earned);