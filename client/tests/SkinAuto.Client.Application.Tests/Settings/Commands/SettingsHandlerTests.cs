using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Settings.Commands;
using SkinAuto.Client.Application.Startup;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;
using DomainSettings = SkinAuto.Client.Domain.Settings;

namespace SkinAuto.Client.Application.Tests.Settings.Commands;

public class SettingsHandlerTests
{
    [Test]
    public async Task Update_AppliesChanges_AndPersists()
    {
        var settings = new DomainSettings();
        var store = new Mock<ISettingsStore>();
        store.Setup(s => s.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(settings);
        var handler = new UpdateSettingsHandler(store.Object, Mock.Of<ISecretStore>(), new NullTrayIcon());

        var view = await handler.HandleAsync(new UpdateSettingsCommand(
            "de", VerboseActivity: true, ActivityCollapsed: true, NotificationsEnabled: false, KeepRunningOnClose: false));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(view.Language, Is.EqualTo("de"));
            Assert.That(view.VerboseActivity, Is.True);
            Assert.That(view.ActivityCollapsed, Is.True);
            Assert.That(view.NotificationsEnabled, Is.False);
            Assert.That(view.KeepRunningOnClose, Is.False);
            Assert.That(view.TraySupported, Is.False);
        }

        store.Verify(s => s.SaveAsync(settings, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void Update_BlankLanguage_Throws()
    {
        var handler = new UpdateSettingsHandler(SettingsStore(new DomainSettings()), Mock.Of<ISecretStore>(), new NullTrayIcon());

        Assert.That(
            async () => await handler.HandleAsync(new UpdateSettingsCommand("   ", false, false, true, true)),
            Throws.TypeOf<DomainException>());
    }

    [Test]
    public async Task SetApiKey_ValidKeyMatchingSteam_StoresSecret()
    {
        var secrets = new Mock<ISecretStore>();
        var venue = TestOperator.Create();
        venue.Setup(m => m.ResolveOwnerSteamIdAsync("market-key", It.IsAny<CancellationToken>())).ReturnsAsync(76561197960287930UL);
        var session = new Mock<ISteamSessionManager>();
        session.Setup(s => s.GetSteamIdAsync(It.IsAny<CancellationToken>())).ReturnsAsync((ulong?)76561197960287930UL);

        await Handler(secrets, venue, session.Object).HandleAsync(new SetApiKeyCommand(OperatorId.Tm, "market-key"));

        secrets.Verify(s => s.SetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot), "market-key", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void SetApiKey_InvalidKey_ThrowsAndDoesNotStore()
    {
        var secrets = new Mock<ISecretStore>();
        var venue = TestOperator.Create();
        venue.Setup(m => m.ResolveOwnerSteamIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((ulong?)null);
        var handler = Handler(secrets, venue, Mock.Of<ISteamSessionManager>());

        Assert.That(async () => await handler.HandleAsync(new SetApiKeyCommand(OperatorId.Tm, "bad")), Throws.InstanceOf<DomainException>());
        secrets.Verify(s => s.SetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public void SetApiKey_KeyForDifferentSteamAccount_ThrowsAndDoesNotStore()
    {
        var secrets = new Mock<ISecretStore>();
        var venue = TestOperator.Create();
        venue.Setup(m => m.ResolveOwnerSteamIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(11111UL);
        var session = new Mock<ISteamSessionManager>();
        session.Setup(s => s.GetSteamIdAsync(It.IsAny<CancellationToken>())).ReturnsAsync((ulong?)22222UL);
        var handler = Handler(secrets, venue, session.Object);

        Assert.That(async () => await handler.HandleAsync(new SetApiKeyCommand(OperatorId.Tm, "other-account-key")), Throws.InstanceOf<DomainException>());
        secrets.Verify(s => s.SetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static SetApiKeyHandler Handler(Mock<ISecretStore> secrets, Mock<ITestOperator> venue, ISteamSessionManager session) =>
        new(secrets.Object, TestOperator.Registry(venue.Object), session, TestCurrencySync.Confirmed());

    private static ISettingsStore SettingsStore(DomainSettings settings)
    {
        var store = new Mock<ISettingsStore>();
        store.Setup(s => s.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(settings);
        return store.Object;
    }
}