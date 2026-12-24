using SkinAuto.Client.Application.Ports;
using System.Collections.Concurrent;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// Whatever the gate last said, held for readiness to read. No TTL, unlike the wallet's: the verdict changes once in an
// account's life, and the gate is passed often enough that a stale copy cannot outlive the truth for long.
//
// Keyed by SteamID rather than per profile, because the only place a verdict is ever visible is one HTTP pipeline shared
// by every profile - and what that pipeline knows is not which profile asked but which account's cookie the request
// carried. With two profiles holding two Steam accounts, the account is the answer that matters anyway.
//
// An account missing here means nobody has asked yet, which is not the same as refused and must never be reported as one.
internal sealed class SteamEligibilityCache : IVenueAccountCache
{
    private readonly ConcurrentDictionary<ulong, SteamEligibility> _verdicts = new();

    public SteamEligibility? For(ulong steamId) => _verdicts.TryGetValue(steamId, out var verdict) ? verdict : null;

    public void Set(ulong steamId, SteamEligibility eligibility) => _verdicts[steamId] = eligibility;

    public void Clear() => _verdicts.Clear();
}