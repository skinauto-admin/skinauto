using Moq;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Infrastructure.Steam;

namespace SkinAuto.Client.Integration.Tests.Operators;

public class SteamTokenProviderTests
{
    private readonly Mock<ISteamSessionManager> _session = new();

    [Test]
    public async Task GetToken_IsTheSessionAccessToken()
    {
        _session.Setup(s => s.GetAccessTokenAsync(It.IsAny<CancellationToken>())).ReturnsAsync("access-jwt");

        Assert.That(await new SteamTokenProvider(_session.Object).GetTokenAsync(), Is.EqualTo("access-jwt"));
    }

    [Test]
    public async Task GetToken_NoSession_ReturnsNull()
    {
        _session.Setup(s => s.GetAccessTokenAsync(It.IsAny<CancellationToken>())).ReturnsAsync((string?)null);

        Assert.That(await new SteamTokenProvider(_session.Object).GetTokenAsync(), Is.Null);
    }

    [Test]
    public async Task IsConnected_ReflectsTheSession()
    {
        _session.Setup(s => s.HasSessionAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);

        Assert.That(await new SteamTokenProvider(_session.Object).IsConnectedAsync(), Is.True);
    }
}