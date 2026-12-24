using System.Security.Cryptography;
using System.Text.Json;

namespace SkinAuto.Client.Integration.Tests.Steam;

// Builds .maFiles the way Steam Desktop Authenticator writes them, including its encrypted form.
internal static class MaFiles
{
    public static readonly string SharedSecret = Convert.ToBase64String(Enumerable.Range(1, 20).Select(i => (byte)i).ToArray());

    public static readonly string IdentitySecret = Convert.ToBase64String(Enumerable.Range(21, 20).Select(i => (byte)i).ToArray());

    public static string Plain(
        ulong? steamId,
        string? sharedSecret = null,
        string? identitySecret = null,
        string? deviceId = "android:sda-device",
        string? revocationCode = "R54321") =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["shared_secret"] = sharedSecret ?? SharedSecret,
            ["identity_secret"] = identitySecret ?? IdentitySecret,
            ["device_id"] = deviceId,
            ["revocation_code"] = revocationCode,
            ["account_name"] = "trader",
            ["Session"] = steamId is { } id ? new Dictionary<string, object> { ["SteamID"] = id } : null,
        });

    // SDA's FileEncryptor.EncryptData, copied as written (Jessecar96/SteamDesktopAuthenticator) - obsolete APIs and
    // all - so the reader is checked against what SDA actually emits, not a re-derivation of it.
    public static (string MaFile, string Manifest) Encrypted(string plain, string passphrase, int decoyEntries = 0, string? damagedEntryIv = null)
    {
        var salt = Convert.ToBase64String(RandomNumberGenerator.GetBytes(8));
        var iv = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));

        var entries = Enumerable.Range(0, decoyEntries)
            .Select(_ => Entry(Convert.ToBase64String(RandomNumberGenerator.GetBytes(8)), Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)), "other.maFile"))
            .Concat(damagedEntryIv is null ? [] : [Entry(salt, damagedEntryIv, "damaged.maFile")])
            .Append(Entry(salt, iv, "76561198000000104.maFile"));
        return (SdaEncryptData(passphrase, salt, iv, plain), JsonSerializer.Serialize(new { encrypted = true, entries }));
    }

#pragma warning disable SYSLIB0022, SYSLIB0041, SYSLIB0060
    private static string SdaEncryptData(string password, string passwordSalt, string IV, string plaintext)
    {
        byte[] key;
        using (Rfc2898DeriveBytes pbkdf2 = new(password, Convert.FromBase64String(passwordSalt), 50000))
        {
            key = pbkdf2.GetBytes(32);
        }

        byte[] ciphertext;
        using (RijndaelManaged aes256 = new())
        {
            aes256.Key = key;
            aes256.IV = Convert.FromBase64String(IV);
            aes256.Padding = PaddingMode.PKCS7;
            aes256.Mode = CipherMode.CBC;

            ICryptoTransform encryptor = aes256.CreateEncryptor(aes256.Key, aes256.IV);

            using MemoryStream msEncrypt = new();
            using CryptoStream csEncrypt = new(msEncrypt, encryptor, CryptoStreamMode.Write);
            using (StreamWriter swEncypt = new(csEncrypt))
            {
                swEncypt.Write(plaintext);
            }
            ciphertext = msEncrypt.ToArray();
        }
        return Convert.ToBase64String(ciphertext);
    }
#pragma warning restore SYSLIB0022, SYSLIB0041, SYSLIB0060

    private static Dictionary<string, object> Entry(string salt, string iv, string filename) => new()
    {
        ["encryption_iv"] = iv,
        ["encryption_salt"] = salt,
        ["filename"] = filename,
        ["steamid"] = 76561198000000104UL,
    };
}