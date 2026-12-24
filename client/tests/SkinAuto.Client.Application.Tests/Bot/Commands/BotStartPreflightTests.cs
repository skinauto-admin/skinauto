using Moq;
using SkinAuto.Client.Application.Bot.Commands;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Startup;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Application.Tests.Bot.Commands;

public class BotStartPreflightTests
{
    [Test]
    public void SteamConnected_DoesNotThrow()
    {
        Assert.DoesNotThrowAsync(() => Preflight(dryRun: false).EnsureReadyAsync());
    }

    [Test]
    public void SteamNotConnected_Throws()
    {
        Assert.ThrowsAsync<DomainException>(() => Preflight(dryRun: false, steamConnected: false).EnsureReadyAsync());
    }

    [Test]
    public void DryRun_StartsWithoutSteam()
    {
        Assert.DoesNotThrowAsync(() => Preflight(dryRun: true, steamConnected: false).EnsureReadyAsync());
    }

    [Test]
    public async Task EnsureReadyAsync_WaitsForTheStartupChecks()
    {
        var startup = new StartupChecks();
        var ready = Preflight(dryRun: true, startup: startup).EnsureReadyAsync();
        await Task.Yield();
        var waited = !ready.IsCompleted;

        startup.Finish();
        await ready;

        Assert.That(waited, Is.True);
    }

    private static BotStartPreflight Preflight(
        bool dryRun, bool steamConnected = true, StartupChecks? startup = null)
    {
        var policy = new Mock<IBuyExecutionPolicy>();
        policy.SetupGet(p => p.DryRun).Returns(dryRun);
        var steam = new Mock<ISteamTokenProvider>();
        steam.Setup(s => s.IsConnectedAsync(It.IsAny<CancellationToken>())).ReturnsAsync(steamConnected);

        return new BotStartPreflight(policy.Object, steam.Object, startup ?? TestProfiles.FinishedStartup());
    }
}