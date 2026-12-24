namespace SkinAuto.Client.Application.Ports.Operators;

// Trading on the Steam Community Market is the one thing this app does that Valve has not sanctioned, so it is gated on
// an explicit acknowledgement rather than left to a checkbox next to a switch. The date is kept, not just the fact: a
// user asked months later what they agreed to should get an answer, and support needs the same.
public interface ISteamTradingConsent
{
    Task<DateTimeOffset?> AcceptedAtAsync(CancellationToken cancellationToken = default);

    Task AcceptAsync(CancellationToken cancellationToken = default);

    // Restoring a backup carries the acceptance the user gave on the old install, keeping its original date.
    Task RestoreAsync(DateTimeOffset acceptedAt, CancellationToken cancellationToken = default);
}