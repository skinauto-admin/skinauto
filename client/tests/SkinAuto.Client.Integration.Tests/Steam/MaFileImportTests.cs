using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Infrastructure.Steam;

namespace SkinAuto.Client.Integration.Tests.Steam;

public class MaFileImportTests : SteamTestBase
{
    private Task SignInAsync() =>
        StoreSecretAsync(SecretNames.SteamMobileRefreshToken, FakeSteamApiHandler.MakeJwt(Steam.SteamId));

    private Task ImportAsync(string maFile, string? manifest = null, string? passphrase = null) =>
        Authenticator.ImportMaFileAsync(new MaFileUpload(maFile, manifest, passphrase));

    [Test]
    public async Task Import_ValidMaFile_LinksItsAuthenticatorWithoutAddingANewOne()
    {
        await SignInAsync();

        await ImportAsync(MaFiles.Plain(Steam.SteamId));

        var status = await Authenticator.GetStatusAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await SecretAsync(SecretNames.SteamSharedSecret), Is.EqualTo(MaFiles.SharedSecret));
            Assert.That(await SecretAsync(SecretNames.SteamIdentitySecret), Is.EqualTo(MaFiles.IdentitySecret));
            Assert.That(await SecretAsync(SecretNames.SteamDeviceId), Is.EqualTo("android:sda-device"));
            Assert.That(await SecretAsync(SecretNames.SteamRevocationCode), Is.EqualTo("R54321"));
            Assert.That(status.Linked, Is.True);
            Assert.That(status.SteamId, Is.EqualTo(Steam.SteamId));
            Assert.That(status.BackupsAcknowledged, Is.False);
            Assert.That(Steam.CallsTo("AddAuthenticator"), Is.Zero);
            Assert.That(Community.CallsTo("getlist"), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task Import_EncryptedMaFile_Links()
    {
        await SignInAsync();
        var (maFile, manifest) = MaFiles.Encrypted(MaFiles.Plain(Steam.SteamId), "hunter2");

        await ImportAsync(maFile, manifest, "hunter2");

        Assert.That((await Authenticator.GetStatusAsync()).Linked, Is.True);
    }

    [Test]
    public async Task Import_MaFileWithoutDeviceId_DerivesOneFromTheSteamId()
    {
        await SignInAsync();

        await ImportAsync(MaFiles.Plain(Steam.SteamId, deviceId: null));

        Assert.That(await SecretAsync(SecretNames.SteamDeviceId), Does.StartWith("android:"));
    }

    [Test]
    public async Task Import_MaFileForAnotherAccount_IsRefusedAndStoresNothing()
    {
        await SignInAsync();

        Task import() => ImportAsync(MaFiles.Plain(Steam.SteamId + 1));

        using (Assert.EnterMultipleScope())
        {
            await Assert.ThatAsync(import, Throws.InvalidOperationException.With.Message.Contains("signed in as"));
            Assert.That(await SecretAsync(SecretNames.SteamSharedSecret), Is.Null);
        }
    }

    [Test]
    public async Task Import_WhenTheIdentitySecretIsNotTheAccounts_IsRefusedAndStoresNothing()
    {
        await SignInAsync();
        Community.ExpectedIdentitySecret = Convert.ToBase64String(new byte[20]);
        Task import() => ImportAsync(MaFiles.Plain(Steam.SteamId));

        using (Assert.EnterMultipleScope())
        {
            await Assert.ThatAsync(import, Throws.InvalidOperationException.With.Message.Contains("didn't accept"));
            Assert.That((await Authenticator.GetStatusAsync()).Linked, Is.False);
        }
    }

    [Test]
    public async Task Import_SignsTheCheckWithTheFilesIdentitySecret()
    {
        await SignInAsync();
        Community.ExpectedIdentitySecret = MaFiles.IdentitySecret;

        await ImportAsync(MaFiles.Plain(Steam.SteamId));

        Assert.That((await Authenticator.GetStatusAsync()).Linked, Is.True);
    }

    [Test]
    public async Task Import_WhenTheCachedSessionIsStale_RetriesWithAFreshOne()
    {
        await SignInAsync();
        Community.NeedAuthResponses = 1;

        await ImportAsync(MaFiles.Plain(Steam.SteamId));

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await Authenticator.GetStatusAsync()).Linked, Is.True);
            Assert.That(Community.CallsTo("getlist"), Is.EqualTo(2));
        }
    }

    [Test]
    public async Task Import_WhenSteamKeepsRefusingTheSession_AsksToSignInAgainAndStoresNothing()
    {
        await SignInAsync();
        Community.NeedAuthResponses = 2;
        Task import() => ImportAsync(MaFiles.Plain(Steam.SteamId));

        using (Assert.EnterMultipleScope())
        {
            await Assert.ThatAsync(import, Throws.InvalidOperationException.With.Message.Contains("Sign in to Steam again"));
            Assert.That(await SecretAsync(SecretNames.SteamSharedSecret), Is.Null);
        }
    }

    [Test]
    public async Task Import_WhenSteamIsUnreachable_SaysSo()
    {
        await SignInAsync();
        Community.ListUnreachable = true;

        await Assert.ThatAsync(() => ImportAsync(MaFiles.Plain(Steam.SteamId)), Throws.InvalidOperationException.With.Message.Contains("Couldn't reach Steam"));
    }

    [Test]
    public void Import_BeforeSigningIn_IsRefused()
    {
        Assert.That(() => ImportAsync(MaFiles.Plain(Steam.SteamId)), Throws.InvalidOperationException.With.Message.Contains("Sign in to Steam first"));
    }

    [Test]
    public async Task Import_WhenAlreadyLinked_IsRefused()
    {
        await SignInAsync();
        await SeedAuthenticatorRowAsync();

        await Assert.ThatAsync(() => ImportAsync(MaFiles.Plain(Steam.SteamId)), Throws.InvalidOperationException.With.Message.Contains("already has an authenticator"));
    }

    [Test]
    public async Task Import_ThenLoginCode_ComesFromTheImportedSharedSecret()
    {
        await SignInAsync();
        await ImportAsync(MaFiles.Plain(Steam.SteamId));

        var code = await Authenticator.GenerateLoginCodeAsync();

        Assert.That(code.Code, Is.EqualTo(SteamGuard.GenerateAuthCode(MaFiles.SharedSecret, Steam.ServerTime)));
    }
}