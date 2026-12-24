using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Infrastructure.Steam;

namespace SkinAuto.Client.Integration.Tests.Steam;

public class MaFileReaderTests
{
    private const ulong SteamId = 76561198000000104UL;

    private static MaFileSecrets Read(string maFile, string? manifest = null, string? passphrase = null) =>
        MaFileReader.Read(new MaFileUpload(maFile, manifest, passphrase));

    [Test]
    public void Read_PlainFile_ReturnsItsAuthenticator()
    {
        var secrets = Read(MaFiles.Plain(SteamId));

        Assert.That(secrets, Is.EqualTo(new MaFileSecrets(SteamId, MaFiles.SharedSecret, MaFiles.IdentitySecret, "android:sda-device", "R54321")));
    }

    [Test]
    public void Read_FileWithByteOrderMark_IsParsed()
    {
        Assert.That(Read("\uFEFF" + MaFiles.Plain(SteamId)).SteamId, Is.EqualTo(SteamId));
    }

    [Test]
    public void Read_SteamIdWrittenAsString_IsParsed()
    {
        var secrets = Read(MaFiles.Plain(null).Replace("\"Session\":null", $"\"steamid\":\"{SteamId}\"", StringComparison.Ordinal));

        Assert.That(secrets.SteamId, Is.EqualTo(SteamId));
    }

    [Test]
    public void Read_NoSteamId_LeavesItForTheSessionToSupply()
    {
        Assert.That(Read(MaFiles.Plain(null)).SteamId, Is.Null);
    }

    [Test]
    public void Read_EncryptedWithManifestAndPassphrase_Decrypts()
    {
        var (maFile, manifest) = MaFiles.Encrypted(MaFiles.Plain(SteamId), "hunter2", decoyEntries: 2);

        Assert.That(Read(maFile, manifest, "hunter2").SharedSecret, Is.EqualTo(MaFiles.SharedSecret));
    }

    [Test]
    public void Read_EncryptedWithADamagedManifestEntry_StillFindsTheRightOne()
    {
        var (maFile, manifest) = MaFiles.Encrypted(MaFiles.Plain(SteamId), "hunter2", damagedEntryIv: "AQID");

        Assert.That(Read(maFile, manifest, "hunter2").SharedSecret, Is.EqualTo(MaFiles.SharedSecret));
    }

    [Test]
    public void Read_EncryptedNamedAsInTheManifest_Decrypts()
    {
        var (maFile, manifest) = MaFiles.Encrypted(MaFiles.Plain(SteamId), "hunter2", decoyEntries: 3);

        var secrets = MaFileReader.Read(new MaFileUpload(maFile, manifest, "hunter2", "76561198000000104.maFile"));

        Assert.That(secrets.SharedSecret, Is.EqualTo(MaFiles.SharedSecret));
    }

    [Test]
    public void Read_EncryptedWithWrongPassphrase_Throws()
    {
        var (maFile, manifest) = MaFiles.Encrypted(MaFiles.Plain(SteamId), "hunter2");

        Assert.That(() => Read(maFile, manifest, "wrong"), Throws.InvalidOperationException.With.Message.Contains("Wrong SDA passphrase"));
    }

    [Test]
    public void Read_EncryptedWithoutManifest_AsksForIt()
    {
        var (maFile, _) = MaFiles.Encrypted(MaFiles.Plain(SteamId), "hunter2");

        Assert.That(() => Read(maFile), Throws.InvalidOperationException.With.Message.Contains("manifest.json"));
    }

    [Test]
    public void Read_ManifestThatIsNotSdas_Throws()
    {
        var (maFile, _) = MaFiles.Encrypted(MaFiles.Plain(SteamId), "hunter2");

        Assert.That(() => Read(maFile, "{\"foo\":1}", "hunter2"), Throws.InvalidOperationException.With.Message.Contains("manifest.json"));
    }

    [Test]
    public void Read_NoRevocationCode_IsRefused()
    {
        Assert.That(() => Read(MaFiles.Plain(SteamId, revocationCode: null)), Throws.InvalidOperationException.With.Message.Contains("no revocation code"));
    }

    private static IEnumerable<TestCaseData> BadSharedSecrets()
    {
        yield return new TestCaseData(string.Empty).SetArgDisplayNames("missing");
        yield return new TestCaseData("not-base64!").SetArgDisplayNames("not base64");
        yield return new TestCaseData("AQID").SetArgDisplayNames("too short");
    }

    [TestCaseSource(nameof(BadSharedSecrets))]
    public void Read_BadSharedSecret_IsRefused(string shared)
    {
        Assert.That(() => Read(MaFiles.Plain(SteamId, sharedSecret: shared)), Throws.InvalidOperationException.With.Message.Contains("no authenticator secrets"));
    }

    [Test]
    public void Read_NotJson_Throws()
    {
        Assert.That(() => Read("{ this is not json"), Throws.InvalidOperationException.With.Message.Contains("isn't a .maFile"));
    }

    [Test]
    public void DeviceIdFor_IsStableAndShapedLikeAPhone()
    {
        var first = MaFileReader.DeviceIdFor(SteamId);
        var second = MaFileReader.DeviceIdFor(SteamId);

        Assert.That(first, Does.Match("^android:[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$").And.EqualTo(second));
    }
}