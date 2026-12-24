using SkinAuto.Client.Application.Sending;

namespace SkinAuto.Client.Application.Ports;

public interface ISteamConfirmations
{
    // Linked authenticator + a usable mobile session. When false the engine no-ops (paused).
    Task<bool> IsReadyAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PendingConfirmation>?> FetchPendingAsync(CancellationToken cancellationToken = default);

    // Sends op=allow for a single confirmation. Returns whether Steam accepted it.
    Task<bool> ConfirmAsync(PendingConfirmation confirmation, CancellationToken cancellationToken = default);

    // Sends op=cancel (reject) for a single confirmation. Returns whether Steam accepted it.
    Task<bool> DenyAsync(PendingConfirmation confirmation, CancellationToken cancellationToken = default);
}