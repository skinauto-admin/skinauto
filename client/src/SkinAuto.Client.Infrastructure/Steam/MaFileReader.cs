using SkinAuto.Client.Application.Ports;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SkinAuto.Client.Infrastructure.Steam;

internal sealed record MaFileSecrets(ulong? SteamId, string SharedSecret, string IdentitySecret, string? DeviceId, string RevocationCode);

// Reads the authenticator out of a Steam Desktop Authenticator .maFile, plain or SDA-encrypted. Parsed by hand rather
// than into a DTO: SDA, other bots and phone extractions disagree on whether SteamID is a number or a string.
internal static class MaFileReader
{
    // SDA's FileEncryptor: Rfc2898DeriveBytes (PBKDF2-SHA1) into AES-256-CBC with PKCS7, ciphertext base64.
    private const int Pbkdf2Iterations = 50_000;
    private const int KeySize = 32;
    private const int SecretSize = 20;

    public static MaFileSecrets Read(MaFileUpload upload)
    {
        var text = Clean(upload.MaFile);
        return text.StartsWith('{') ? Parse(text) : Parse(Decrypt(text, upload));
    }

    // For the odd hand-made file without a device_id - SDA always writes one (a random android:GUID). Steam only needs
    // one shaped like a phone's; deriving it from the SteamID keeps it stable across re-imports.
    public static string DeviceIdFor(ulong steamId)
    {
        var hex = Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(steamId.ToString(CultureInfo.InvariantCulture))));
        return $"android:{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..32]}";
    }

    private static MaFileSecrets Parse(string json)
    {
        using var document = Document(json);
        var root = document.RootElement;
        var shared = String(root, "shared_secret");
        var identity = String(root, "identity_secret");
        if (!IsSecret(shared) || !IsSecret(identity))
        {
            throw new InvalidOperationException("This .maFile has no authenticator secrets in it. Choose the file named after your SteamID in SDA's maFiles folder.");
        }

        // The backup gate shows it and unlink needs it, so an authenticator without one would be stuck on this device.
        var revocation = String(root, "revocation_code")
            ?? throw new InvalidOperationException("This .maFile has no revocation code, and without one the authenticator could never be removed. Use the original .maFile from SDA's maFiles folder.");

        var session = root.TryGetProperty("Session", out var s) && s.ValueKind == JsonValueKind.Object ? s : default;
        var steamId = SteamId(session, "SteamID") ?? SteamId(root, "steamid");
        return new MaFileSecrets(steamId, shared!, identity!, String(root, "device_id"), revocation);
    }

    private static JsonDocument Document(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("This isn't a .maFile. Choose the file named after your SteamID in SDA's maFiles folder.");
        }
    }

    private static string Decrypt(string cipherText, MaFileUpload upload)
    {
        if (upload is not { Manifest: { } manifest, Passphrase: { Length: > 0 } passphrase } || string.IsNullOrWhiteSpace(manifest))
        {
            throw new InvalidOperationException("This .maFile is encrypted. Also choose manifest.json from the same maFiles folder and enter your SDA passphrase.");
        }

        byte[] data;
        List<(string Salt, string Iv, string? File)> entries;
        try
        {
            data = Convert.FromBase64String(cipherText);
            using var document = JsonDocument.Parse(manifest);
            entries = [.. document.RootElement.GetProperty("entries").EnumerateArray()
                .Select(e => (Salt: String(e, "encryption_salt"), Iv: String(e, "encryption_iv"), File: String(e, "filename")))
                .Where(e => e.Salt is not null && e.Iv is not null)
                .Select(e => (e.Salt!, e.Iv!, e.File))];
        }
        catch (Exception e) when (e is FormatException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidOperationException("That doesn't look like SDA's manifest.json, or the .maFile is damaged.");
        }

        // Each try is a 50 000-round key derivation, so the entry SDA filed under this name goes first. A renamed or
        // re-downloaded file breaks that link, so the rest are still tried - the right one is whichever decrypts to JSON.
        foreach (var (salt, iv, _) in entries.OrderByDescending(e => string.Equals(e.File, upload.FileName, StringComparison.OrdinalIgnoreCase)))
        {
            if (TryDecrypt(data, passphrase, salt, iv) is { } decrypted && Clean(decrypted) is var json && json.StartsWith('{'))
            {
                return json;
            }
        }

        throw new InvalidOperationException("Wrong SDA passphrase, or this manifest.json isn't from the same maFiles folder.");
    }

    private static string? TryDecrypt(byte[] data, string passphrase, string salt, string iv)
    {
        try
        {
            // SDA's .maFile format fixes the iteration count and SHA1; anything else derives a key that cannot read the file.
#pragma warning disable S5344
            var key = Rfc2898DeriveBytes.Pbkdf2(passphrase, Convert.FromBase64String(salt), Pbkdf2Iterations, HashAlgorithmName.SHA1, KeySize);
#pragma warning restore S5344
            using var aes = Aes.Create();
            aes.Key = key;
            return Encoding.UTF8.GetString(aes.DecryptCbc(data, Convert.FromBase64String(iv), PaddingMode.PKCS7));
        }
        // ArgumentException: an IV that doesn't decode to 16 bytes - one damaged entry must not stop the search.
        catch (Exception e) when (e is CryptographicException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    // Trim() leaves a UTF-8 byte-order mark in place, and an editor that re-saved the file may have added one.
    private static string Clean(string text) => text.Trim().TrimStart('\uFEFF').TrimStart();

    private static bool IsSecret(string? value)
    {
        var buffer = new byte[SecretSize];
        return value is not null && Convert.TryFromBase64String(value, buffer, out var written) && written == SecretSize;
    }

    private static string? String(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
        && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : null;

    private static ulong? SteamId(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetUInt64(out var id) && id > 0 => id,
            JsonValueKind.String when ulong.TryParse(value.GetString(), CultureInfo.InvariantCulture, out var id) && id > 0 => id,
            _ => null,
        };
    }
}