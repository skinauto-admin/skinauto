using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Integration.Tests.Steam;

public class SteamSessionManagerTests : SteamTestBase
{
    [Test]
    public async Task NotLinked_ReturnsNull()
    {
        Assert.That(await Session.HasSessionAsync(), Is.False);
        Assert.That(await Session.GetAccessTokenAsync(), Is.Null);
        Assert.That(await Session.GetSteamIdAsync(), Is.Null);
    }

    [Test]
    public async Task Linked_MintsAccessTokenFromRefreshToken_AndCaches()
    {
        await StoreSecretAsync(SecretNames.SteamMobileRefreshToken, FakeSteamApiHandler.MakeJwt(Steam.SteamId));

        Assert.That(await Session.GetAccessTokenAsync(), Is.Not.Null);
        Assert.That(await Session.GetAccessTokenAsync(), Is.Not.Null);
        Assert.That(await Session.GetSteamIdAsync(), Is.EqualTo(Steam.SteamId));
        Assert.That(Steam.CallsTo("GenerateAccessTokenForApp"), Is.EqualTo(1));
    }

    [Test]
    public async Task RevokedRefreshToken_ReturnsNull()
    {
        Steam.RenewEResult = "15"; // AccessDenied
        await StoreSecretAsync(SecretNames.SteamMobileRefreshToken, FakeSteamApiHandler.MakeJwt(Steam.SteamId));

        Assert.That(await Session.GetAccessTokenAsync(), Is.Null);
    }

    [Test]
    public async Task GetSteamId_WithoutMintingToken_DecodesFromRefreshToken()
    {
        await StoreSecretAsync(SecretNames.SteamMobileRefreshToken, FakeSteamApiHandler.MakeJwt(Steam.SteamId));

        Assert.That(await Session.GetSteamIdAsync(), Is.EqualTo(Steam.SteamId));
        Assert.That(Steam.CallsTo("GenerateAccessTokenForApp"), Is.EqualTo(0));
    }

    [Test]
    public async Task Renew_RotatesRefreshToken_PersistsNewOne()
    {
        Steam.RenewRotatesRefresh = true;
        var original = FakeSteamApiHandler.MakeJwt(Steam.SteamId, DateTimeOffset.UtcNow.AddDays(200).ToUnixTimeSeconds());
        await StoreSecretAsync(SecretNames.SteamMobileRefreshToken, original);

        await Session.GetAccessTokenAsync();

        Assert.That(await SecretAsync(SecretNames.SteamMobileRefreshToken), Is.Not.EqualTo(original));
    }
}