using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Ports;

public static class SecretNames
{
    public const string ApiKeySlot = "api-key";

    public const string SteamSharedSecret = "steam-shared-secret";

    public const string SteamIdentitySecret = "steam-identity-secret";

    public const string SteamDeviceId = "steam-device-id";

    public const string SteamRevocationCode = "steam-revocation-code";

    public const string SteamMobileRefreshToken = "steam-mobile-refresh-token";

    // The flat "market-api-key" this replaced was only ever TM's.
    public static string OperatorSecret(OperatorId @operator, string slot) =>
        $"operator:{@operator.ToString().ToLowerInvariant()}:{slot}";
}