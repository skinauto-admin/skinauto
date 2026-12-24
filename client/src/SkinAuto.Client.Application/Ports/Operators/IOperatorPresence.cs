namespace SkinAuto.Client.Application.Ports.Operators;

public interface IOperatorPresence
{
    Task<PresencePing> GoOnlineAsync(CancellationToken cancellationToken = default);

    Task GoOfflineAsync(CancellationToken cancellationToken = default);
}

public enum PresenceResult
{
    Online,
    SteamUnavailable,
    Rejected,

    // Refused for a reason the venue is known to give falsely now and then; counts as Rejected only when it repeats.
    Doubtful,
}

// Reason is the market's own words for a refusal, passed on as-is: guessing the cause went wrong before - the card
// blamed the Steam token for a refusal that named the trade link.
public sealed record PresencePing(PresenceResult Result, string? Reason = null);