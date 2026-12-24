using System.Globalization;
using System.Text.Json;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// Steam's own verdict on whether this account may use the market at all. The eligibility gate hands it out as a
// URL-encoded JSON cookie and nothing else on the wire states it, so without reading this the first refusal a user sees
// is their first listing failing. Measured 2026-09-13:
//
//   {"allowed":1,"allowed_at_time":0,"steamguard_required_days":15,"new_device_cooldown_days":0,"time_checked":…}
//
// steamguard_required_days is deliberately not modelled. It reads exactly like a countdown and is a policy constant -
// 15 on an account eligible for years - so treating it as one would refuse every account on the platform. The countdown,
// when there is one, is allowed_at_time.
internal sealed record SteamEligibility(bool Allowed, DateTimeOffset? AllowedAt)
{
    // Null for anything unparseable: a cookie we cannot read is not a refusal, and reporting one would ground a venue
    // over a Steam format change.
    public static SteamEligibility? FromCookie(string cookieValue)
    {
        try
        {
            using var document = JsonDocument.Parse(Uri.UnescapeDataString(cookieValue));
            var root = document.RootElement;
            if (Number(root, "allowed") is not { } allowed)
            {
                return null;
            }

            var at = Number(root, "allowed_at_time");
            return new SteamEligibility(allowed == 1, at is > 0 ? DateTimeOffset.FromUnixTimeSeconds(at.Value) : null);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static long? Number(JsonElement root, string name) =>
        !root.TryGetProperty(name, out var value)
            ? null
            : value.ValueKind switch
            {
                JsonValueKind.Number => value.GetInt64(),
                JsonValueKind.True => 1,
                JsonValueKind.False => 0,
                JsonValueKind.String when long.TryParse(value.GetString(), CultureInfo.InvariantCulture, out var parsed) => parsed,
                _ => null,
            };
}