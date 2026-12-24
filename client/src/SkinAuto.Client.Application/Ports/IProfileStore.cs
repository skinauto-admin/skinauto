using SkinAuto.Client.Domain.Accounts;

namespace SkinAuto.Client.Application.Ports;

public interface IProfileStore
{
    /// Oldest first, so the order a user sees is the order they created them in.
    Task<IReadOnlyList<Profile>> ListAsync(CancellationToken cancellationToken = default);

    Task<Profile?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// Deleted by the user but still holding what the market cleanup needs; nothing else in the app sees these.
    Task<IReadOnlyList<Profile>> ListPendingDeletionAsync(CancellationToken cancellationToken = default);

    Task<bool> NameTakenAsync(string name, Guid? excluding, CancellationToken cancellationToken = default);

    /// Which account it belongs to is the persistence scope's to know, not the caller's - there is one answer and one
    /// place that holds it.
    Task<Profile> CreateAsync(string name, CancellationToken cancellationToken = default);

    Task UpdateAsync(Profile profile, CancellationToken cancellationToken = default);

    Task DeleteAsync(Profile profile, CancellationToken cancellationToken = default);
}