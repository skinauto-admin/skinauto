using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SkinAuto.Client.Application;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Domain.Accounts;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using SkinAuto.Client.Infrastructure;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Infrastructure.Steam;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Steam;

public class DeviceBackupTests
{
    private const ulong SteamId = 76561197960287930;

    private readonly List<(string Dir, ServiceProvider Provider)> _installs = [];

    [TearDown]
    public async Task TearDown()
    {
        foreach (var (_, provider) in _installs)
        {
            await provider.DisposeAsync();
        }

        SqliteConnection.ClearAllPools();

        foreach (var (dir, _) in _installs)
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }

        _installs.Clear();
    }

    [Test]
    public async Task Export_ThenImportOnFreshInstall_MigratesEverythingWithoutRelinking()
    {
        var source = await NewInstallAsync();
        await LinkAsync(source);
        await SetKeyAsync(source, "market-key-123");
        var backup = await Backups(source).ExportAsync("correct horse");

        var target = await NewInstallAsync();
        await Backups(target).ImportAsync(backup, "correct horse");

        Assert.That(await SecretAsync(target, SecretNames.SteamSharedSecret), Is.EqualTo("shared-secret"));
        Assert.That(await SecretAsync(target, SecretNames.SteamIdentitySecret), Is.EqualTo("identity-secret"));
        Assert.That(await SecretAsync(target, SecretNames.SteamDeviceId), Is.EqualTo("android:device-id"));
        Assert.That(await SecretAsync(target, SecretNames.SteamRevocationCode), Is.EqualTo("R12345"));
        Assert.That(await SecretAsync(target, SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot)), Is.EqualTo("market-key-123"));
        Assert.That(await Session(target).HasSessionAsync(), Is.True);

        var status = await target.GetRequiredService<ISteamAuthenticator>().GetStatusAsync();
        Assert.That(status.Linked, Is.True);
        Assert.That(status.SteamId, Is.EqualTo(SteamId));
        Assert.That(status.BackupsAcknowledged, Is.True);
    }

    // Import merges: a machine already holding an account must not have it replaced by the file.
    [Test]
    public async Task Import_OntoAnInstallThatIsAlreadyInUse_AddsAProfileInsteadOfReplacingOne()
    {
        const ulong otherAccount = 76561197960111111UL;
        var install = await NewInstallAsync();
        var original = await ViewedAsync(install);
        await Session(install).StoreSessionAsync(otherAccount, FakeSteamApiHandler.MakeJwt(otherAccount), FakeSteamApiHandler.MakeJwt(otherAccount));

        var source = await NewInstallAsync();
        await LinkAsync(source);
        var backup = await Backups(source).ExportAsync("pw");

        await Backups(install).ImportAsync(backup, "pw");

        var imported = await ViewedAsync(install);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(imported, Is.Not.EqualTo(original));
            Assert.That(await SteamIdAsync(install, imported), Is.EqualTo(SteamId));
            Assert.That(await SteamIdAsync(install, original), Is.EqualTo(otherAccount));
        }
    }

    // Every profile in one file, because a user running three accounts would otherwise export, switch, export again.
    [Test]
    public async Task Export_CarriesEveryProfile_AndImportRestoresThemAll()
    {
        const ulong secondAccount = 76561197960222222UL;
        var source = await NewInstallAsync();
        await LinkAsync(source);
        var second = await AddProfileAsync(source, "Second");
        await LinkAsync(source, second, secondAccount);
        var backup = await Backups(source).ExportAsync("pass");

        var target = await NewInstallAsync();
        await Backups(target).ImportAsync(backup, "pass");

        var restored = await ProfilesAsync(target);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(restored.Select(p => p.Name), Is.EquivalentTo(["Default", "Second"]));
            Assert.That(await SteamIdAsync(target, restored.Single(p => p.Name == "Default").Id), Is.EqualTo(SteamId));
            Assert.That(await SteamIdAsync(target, restored.Single(p => p.Name == "Second").Id), Is.EqualTo(secondAccount));
        }
    }

    // A fresh install has one empty profile. Restoring two into it should leave two, not three with a dead one beside them.
    [Test]
    public async Task Import_OntoAFreshInstall_FillsItsEmptyProfileRatherThanAddingBesideIt()
    {
        var source = await NewInstallAsync();
        await LinkAsync(source);
        await LinkAsync(source, await AddProfileAsync(source, "Second"), 76561197960222222UL);
        var backup = await Backups(source).ExportAsync("pass");

        var target = await NewInstallAsync();
        await Backups(target).ImportAsync(backup, "pass");

        Assert.That(await ProfilesAsync(target), Has.Count.EqualTo(2));
    }

    // Names collide across machines, and the profile already here is the one that keeps its name.
    [Test]
    public async Task Import_WhenTheNameIsTaken_SuffixesTheImportedOne()
    {
        var source = await NewInstallAsync();
        await LinkAsync(source);
        var backup = await Backups(source).ExportAsync("pass");

        var target = await NewInstallAsync();
        await SetKeyAsync(target, "already-here");

        await Backups(target).ImportAsync(backup, "pass");

        Assert.That((await ProfilesAsync(target)).Select(p => p.Name), Is.EquivalentTo(["Default", "Default (2)"]));
    }

    // The lists are what a restore is for as much as the secrets are: "load all my accounts" means their watchlists too.
    [Test]
    public async Task Export_CarriesTheBuyAndSellLists_AndImportRestoresThem()
    {
        var source = await NewInstallAsync();
        await SetKeyAsync(source, "key");
        await AddItemsAsync(source);
        var backup = await Backups(source).ExportAsync("pass");

        var target = await NewInstallAsync();
        await Backups(target).ImportAsync(backup, "pass");

        using var scope = target.CreateScope();
        var buys = await scope.ServiceProvider.GetRequiredService<IBuyItemStore>().ListAsync();
        var sells = await scope.ServiceProvider.GetRequiredService<ISellItemStore>().ListAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(buys.Single().MarketHashName, Is.EqualTo("AK-47 | Redline (Field-Tested)"));
            Assert.That(buys.Single().BasePrice, Is.EqualTo(4.25m));
            Assert.That(buys.Single().Enabled, Is.False);
            Assert.That(sells.Single().MarketHashName, Is.EqualTo("AWP | Asiimov (Field-Tested)"));
            Assert.That(sells.Single().MinPrice, Is.EqualTo(30m));
            Assert.That(sells.Single().Undercut, Is.True);
        }
    }

    [Test]
    public async Task Export_WithSessionOnly_ImportRestoresSessionWithoutLinking()
    {
        var source = await NewInstallAsync();
        await LoginAsync(source);
        var backup = await Backups(source).ExportAsync("pass");

        var target = await NewInstallAsync();
        await Backups(target).ImportAsync(backup, "pass");

        Assert.That(await Session(target).HasSessionAsync(), Is.True);
        var status = await target.GetRequiredService<ISteamAuthenticator>().GetStatusAsync();
        Assert.That(status.Linked, Is.False);
    }

    [Test]
    public async Task Export_WithKeyOnly_ImportRestoresKeyWithoutSession()
    {
        var source = await NewInstallAsync();
        await SetKeyAsync(source, "only-the-key");
        var backup = await Backups(source).ExportAsync("pass");

        var target = await NewInstallAsync();
        await Backups(target).ImportAsync(backup, "pass");

        Assert.That(await SecretAsync(target, SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot)), Is.EqualTo("only-the-key"));
        Assert.That(await Session(target).HasSessionAsync(), Is.False);
    }

    [Test]
    public async Task Import_WrongPassphrase_ThrowsAndLeavesTargetUnlinked()
    {
        var source = await NewInstallAsync();
        await LinkAsync(source);
        var backup = await Backups(source).ExportAsync("right");

        var target = await NewInstallAsync();

        await Assert.ThatAsync(async () => await Backups(target).ImportAsync(backup, "wrong"), Throws.InvalidOperationException);
        Assert.That(await Session(target).HasSessionAsync(), Is.False);
    }

    [Test]
    public async Task Import_TamperedBackup_Throws()
    {
        var source = await NewInstallAsync();
        await LinkAsync(source);
        var backup = await Backups(source).ExportAsync("pass");
        backup[^1] ^= 0xFF;

        var target = await NewInstallAsync();

        await Assert.ThatAsync(async () => await Backups(target).ImportAsync(backup, "pass"), Throws.InvalidOperationException);
    }

    [Test]
    public async Task Export_CarriesTheVenueConfig_AndImportRestoresIt()
    {
        var source = await NewInstallAsync();
        await SetKeyAsync(source, "key");
        await ConfigureAsync(source, c =>
        {
            c.DetectCurrency(Currency.Eur);
            c.PollEvery(TimeSpan.FromSeconds(45));
            c.DisableLiveFeed();
        });
        var backup = await Backups(source).ExportAsync("pass");

        var target = await NewInstallAsync();
        await Backups(target).ImportAsync(backup, "pass");

        var restored = await ConfigAsync(target);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(restored.Currency, Is.EqualTo(Currency.Eur));
            Assert.That(restored.PollInterval, Is.EqualTo(TimeSpan.FromSeconds(45)));
            Assert.That(restored.LiveFeedEnabled, Is.False);
        }
    }

    [Test]
    public async Task Export_CarriesTheSteamTradingConsent_AndImportRestoresItsOriginalDate()
    {
        var acceptedAt = new DateTimeOffset(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);
        var source = await NewInstallAsync();
        await SetKeyAsync(source, "key");
        using (var scope = source.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ISteamTradingConsent>().RestoreAsync(acceptedAt);
        }

        var backup = await Backups(source).ExportAsync("pass");

        var target = await NewInstallAsync();
        await Backups(target).ImportAsync(backup, "pass");

        using var targetScope = target.CreateScope();
        Assert.That(await targetScope.ServiceProvider.GetRequiredService<ISteamTradingConsent>().AcceptedAtAsync(), Is.EqualTo(acceptedAt));
    }

    [Test]
    public async Task Export_WhenNothingToBackUp_Throws()
    {
        var install = await NewInstallAsync();

        await Assert.ThatAsync(async () => await Backups(install).ExportAsync("pass"), Throws.InvalidOperationException);
    }

    [Test]
    public async Task Export_BlankPassphrase_Throws()
    {
        var source = await NewInstallAsync();
        await LinkAsync(source);

        await Assert.ThatAsync(async () => await Backups(source).ExportAsync("   "), Throws.InvalidOperationException);
    }

    [Test]
    public async Task Import_WhenAProfileHereAlreadyHoldsItsSteamAccount_IsRefused_AndAddsNothing()
    {
        var install = await NewInstallAsync();
        await LoginAsync(install);
        var source = await NewInstallAsync();
        await LinkAsync(source);
        var backup = await Backups(source).ExportAsync("pw");

        var import = Assert.CatchAsync<InvalidOperationException>(async () => await Backups(install).ImportAsync(backup, "pw"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(import!.Message, Does.Contain("Default"));
            Assert.That(await ProfilesAsync(install), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task Import_WithAnItemThisVersionWillNotAccept_WritesNothing()
    {
        var source = await NewInstallAsync();
        await SetKeyAsync(source, "key-from-backup");
        await AddItemsAsync(source);
        await CorruptBuyItemAsync(source);
        var backup = await Backups(source).ExportAsync("pw");
        var target = await NewInstallAsync();

        await Assert.ThatAsync(async () => await Backups(target).ImportAsync(backup, "pw"), Throws.TypeOf<DomainException>());

        using var scope = target.CreateScope();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await SecretAsync(target, SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot)), Is.Null);
            Assert.That(await scope.ServiceProvider.GetRequiredService<IBuyItemStore>().ListAsync(), Is.Empty);
            Assert.That(await scope.ServiceProvider.GetRequiredService<ISellItemStore>().ListAsync(), Is.Empty);
        }
    }

    [TestCase((byte)2, "older")]
    [TestCase((byte)4, "newer")]
    public async Task Import_ABackupFromAnotherVersion_SaysSo(byte version, string expected)
    {
        var source = await NewInstallAsync();
        await LinkAsync(source);
        var backup = await Backups(source).ExportAsync("pw");
        backup[0] = version;
        var target = await NewInstallAsync();

        var import = Assert.CatchAsync<InvalidOperationException>(async () => await Backups(target).ImportAsync(backup, "pw"));

        Assert.That(import!.Message, Does.Contain(expected));
    }

    private static async Task CorruptBuyItemAsync(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
        var table = db.Model.FindEntityType(typeof(BuyItem))!.GetTableName();
        var sql = $"UPDATE \"{table}\" SET \"BasePrice\" = 0";
        await db.Database.ExecuteSqlRawAsync(sql);
    }

    private async Task<ServiceProvider> NewInstallAsync()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"skinauto-backup-{Guid.NewGuid():N}");
        var services = new ServiceCollection();
        services.AddClientInfrastructure(new ConfigurationBuilder().Build(), dir);
        // The backup carries operator configs now, so it needs the registry and config service the app layer supplies.
        services.AddClientApplication();
        services.AddSingleton(Mock.Of<IUiNotifier>());
        services.AddHttpClient<SteamCommunityClient>().ConfigurePrimaryHttpMessageHandler(() => new FakeSteamCommunityHandler());
        var provider = services.BuildServiceProvider().WithViewedProfile();
        _installs.Add((dir, provider));

        using var scope = provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ClientDbInitializer>().InitializeAsync();
        return provider;
    }

    private static async Task LoginAsync(ServiceProvider provider) =>
        await provider.GetRequiredService<ISteamSessionManager>()
            .StoreSessionAsync(SteamId, FakeSteamApiHandler.MakeJwt(SteamId), FakeSteamApiHandler.MakeJwt(SteamId));

    private static Task LinkAsync(ServiceProvider provider) => LinkAsync(provider, null, SteamId);

    private static async Task LinkAsync(ServiceProvider provider, Guid? profileId, ulong steamId)
    {
        using var scope = Scope(provider, profileId);
        var secrets = scope.ServiceProvider.GetRequiredService<ISecretStore>();
        await secrets.SetAsync(SecretNames.SteamSharedSecret, "shared-secret");
        await secrets.SetAsync(SecretNames.SteamIdentitySecret, "identity-secret");
        await secrets.SetAsync(SecretNames.SteamDeviceId, "android:device-id");
        await secrets.SetAsync(SecretNames.SteamRevocationCode, "R12345");
        await scope.ServiceProvider.GetRequiredService<ISteamSessionManager>()
            .StoreSessionAsync(steamId, FakeSteamApiHandler.MakeJwt(steamId), FakeSteamApiHandler.MakeJwt(steamId));
    }

    // A scope open on a profile other than the viewed one, which is the only way to reach a second profile's secrets.
    private static IServiceScope Scope(ServiceProvider provider, Guid? profileId) =>
        profileId is { } id
            ? new ProfileScopeFactory(provider.GetRequiredService<IServiceScopeFactory>(), id).CreateScope()
            : provider.CreateScope();

    private static async Task<Guid> AddProfileAsync(ServiceProvider provider, string name)
    {
        using var scope = provider.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<IProfileStore>().CreateAsync(name)).Id;
    }

    private static async Task<IReadOnlyList<Profile>> ProfilesAsync(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IProfileStore>().ListAsync();
    }

    private static Task<Guid> ViewedAsync(ServiceProvider provider) =>
        Task.FromResult(provider.GetRequiredService<IViewedProfile>().Current!.Value);

    private static async Task<ulong?> SteamIdAsync(ServiceProvider provider, Guid profileId)
    {
        using var scope = Scope(provider, profileId);
        return await scope.ServiceProvider.GetRequiredService<ISteamSessionManager>().GetSteamIdAsync();
    }

    // Disabled on purpose: a restore that silently re-enables a rule the user turned off would start bidding for them.
    private static async Task AddItemsAsync(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        var rules = scope.ServiceProvider.GetRequiredService<IOperatorRegistry>().Get(OperatorId.Tm).Rules;
        var buy = BuyItem.Create(
            rules, "cs2", "Redline", "AK-47 | Redline (Field-Tested)", null, null, Currency.Usd,
            4.25m, 6m, capped: true, undercut: false, priceStep: 0.01m, quantity: 2, snipeEnabled: false, snipePrice: null);
        buy.Edit("Redline", Currency.Usd, 4.25m, 6m, true, false, 0.01m, 2, false, null, enabled: false);
        await scope.ServiceProvider.GetRequiredService<IBuyItemStore>().AddAsync(buy);

        var sell = SellItem.Create(
            rules, "cs2", "Asiimov", "AWP | Asiimov (Field-Tested)", null, null, Currency.Usd,
            35m, 30m, capped: true, undercut: true, priceStep: 0.05m, quantity: 1);
        await scope.ServiceProvider.GetRequiredService<ISellItemStore>().AddAsync(sell);
    }

    private static async Task SetKeyAsync(ServiceProvider provider, string key)
    {
        using var scope = provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISecretStore>().SetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot), key);
    }

    private static IDeviceBackupService Backups(ServiceProvider provider) => provider.GetRequiredService<IDeviceBackupService>();

    private static ISteamSessionManager Session(ServiceProvider provider) => provider.GetRequiredService<ISteamSessionManager>();

    private static async Task<string?> SecretAsync(ServiceProvider provider, string name)
    {
        using var scope = provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISecretStore>().GetAsync(name);
    }
    private static async Task ConfigureAsync(ServiceProvider provider, Action<OperatorConfig> change)
    {
        using var scope = provider.CreateScope();
        var configs = scope.ServiceProvider.GetRequiredService<OperatorConfigs>();
        var config = await configs.ForAsync(scope.ServiceProvider.GetRequiredService<IOperatorRegistry>().Get(OperatorId.Tm));
        change(config);
        await configs.SaveAsync(config);
    }

    private static async Task<OperatorConfig> ConfigAsync(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<OperatorConfigs>()
            .ForAsync(scope.ServiceProvider.GetRequiredService<IOperatorRegistry>().Get(OperatorId.Tm));
    }
}