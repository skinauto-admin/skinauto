using SkinAuto.Client.Domain.Activity;

namespace SkinAuto.Client.Application.Ports;

// Storage for what the delivery pass has already done to a sold asset. Deliberately dumb: the retry window and the
// refusal backoff are policy and stay with OutstandingDeliveries, so this seam only reads and writes rows.
public interface IDeliveryAttemptStore
{
    Task<IReadOnlyList<DeliveryAttempt>> FindAsync(IReadOnlyList<long> assets, CancellationToken cancellationToken = default);

    Task UpsertAsync(IReadOnlyList<DeliveryAttempt> attempts, CancellationToken cancellationToken = default);

    Task DeleteAsync(IReadOnlyList<long> assets, CancellationToken cancellationToken = default);

    // Nothing ever comes back to say a sale finished - the venue just stops listing it - so rows are retired on age.
    Task PruneAsync(DateTimeOffset before, CancellationToken cancellationToken = default);
}