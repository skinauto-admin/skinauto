using System.Security.Cryptography;
using System.Text;

namespace SkinAuto.Client.Infrastructure.Steam;

// Steam Guard TOTP + mobile-confirmation HMAC. Algorithm mirrors geel9/SteamAuth (MIT); validated end-to-end
// in spikes/steam-conf-poc. Pure — no I/O — so it is unit-tested against known SteamAuth vectors.
internal static class SteamGuard
{
    private const string SteamChars = "23456789BCDFGHJKMNPQRTVWXY";

    public const int CodePeriodSeconds = 30;

    public static string GenerateAuthCode(string sharedSecretBase64, long unixTime)
    {
        var counter = unixTime / CodePeriodSeconds;
        var timeBytes = new byte[8];
        for (var i = 7; i >= 0; i--) { timeBytes[i] = (byte)(counter & 0xFF); counter >>= 8; }

        using var hmac = new HMACSHA1(Convert.FromBase64String(sharedSecretBase64));
        var hash = hmac.ComputeHash(timeBytes);

        var b = hash[^1] & 0x0F;
        var codePoint =
            ((hash[b] & 0x7F) << 24) |
            ((hash[b + 1] & 0xFF) << 16) |
            ((hash[b + 2] & 0xFF) << 8) |
            (hash[b + 3] & 0xFF);

        var code = new StringBuilder(5);
        for (var i = 0; i < 5; i++)
        {
            code.Append(SteamChars[codePoint % SteamChars.Length]);
            codePoint /= SteamChars.Length;
        }
        return code.ToString();
    }

    // tag is the operation: "list" (getlist), "accept"/"reject"/"allow" (ajaxop), "details".
    public static string GenerateConfirmationHash(string identitySecretBase64, long unixTime, string tag)
    {
        var tagBytes = Encoding.ASCII.GetBytes(tag);
        var tagLen = Math.Min(tagBytes.Length, 32);
        var buffer = new byte[8 + tagLen];

        var time = unixTime;
        for (var i = 7; i >= 0; i--) { buffer[i] = (byte)(time & 0xFF); time >>= 8; }
        Array.Copy(tagBytes, 0, buffer, 8, tagLen);

        using var hmac = new HMACSHA1(Convert.FromBase64String(identitySecretBase64));
        return Convert.ToBase64String(hmac.ComputeHash(buffer));
    }
}