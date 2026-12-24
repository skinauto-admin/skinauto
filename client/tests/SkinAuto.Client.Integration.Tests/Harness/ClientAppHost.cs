using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Operators.Commands;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Application.Profiles.Commands;
using SkinAuto.Client.Application.Startup;
using SkinAuto.Client.Application.Updates;
using SkinAuto.Client.Domain.Accounts;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Custody;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using SkinAuto.Client.Infrastructure.Accounts;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Infrastructure.Startup;
using SkinAuto.Client.Shell;
using SkinAuto.Client.Shell.Configuration;
using WireMock.Server;

namespace SkinAuto.Client.Integration.Tests.Harness;

public sealed class ClientAppHost : IAsyncDisposable
{
    public const ulong SteamId = 76561197960287930;

    private readonly WebApplication _app;
    private readonly string _dataDirectory;
    private readonly bool _ownsDataDirectory;

    private ClientAppHost(WebApplication app, WireMockServer wire, string dataDirectory, bool ownsDataDirectory, HttpClient client, FakeUpdateInstaller updateInstaller, FakeExternalBrowser browser)
    {
        Browser = browser;
        _app = app;
        Wire = wire;
        _dataDirectory = dataDirectory;
        _ownsDataDirectory = ownsDataDirectory;
        Client = client;
        UpdateInstaller = updateInstaller;
    }

    public WireMockServer Wire { get; }

    public HttpClient Client { get; }

    public FakeUpdateInstaller UpdateInstaller { get; }

    public FakeExternalBrowser Browser { get; }

    public IServiceProvider Services => _app.Services;

    public static async Task<ClientAppHost> StartAsync(
        string? dataDirectory = null,
        bool withStartupBootstrapper = false,
        Action<WireMockServer>? configureStubs = null,
        Action<IServiceCollection>? configureServices = null,
        bool awaitStartupChecks = true)
    {
        var wire = WireMockServer.Start();
        var url = wire.Url!;
        var ownsDataDirectory = dataDirectory is null;
        dataDirectory ??= Path.Combine(Path.GetTempPath(), $"skinauto-it-{Guid.NewGuid():N}");

        // All config is per-host in-memory (never process-global env vars) so fixtures stay isolated under parallel runs.
        var overrides = new Dictionary<string, string?>
        {
            ["DataDirectory"] = dataDirectory,
            ["Help:DocsUrl"] = "https://site.test",
            ["Help:IssuesUrl"] = "https://issues.test",
            ["Steam:BaseUrl"] = url,
            ["Market:BaseUrl:Cs2"] = url,
            ["Market:BaseUrl:Dota2"] = url,
            ["Market:BaseUrl:Rust"] = url,
            ["Market:BaseUrl:Tf2"] = url,
        };

        var updateInstaller = new FakeUpdateInstaller();
        var builder = Program.CreateAppBuilder([], config => config.AddInMemoryCollection(overrides));
        builder.Services.RemoveAll<IHostedService>();
        if (withStartupBootstrapper)
        {
            builder.Services.AddHostedService<StartupBootstrapper>();
        }

        builder.Services.RemoveAll<IUpdateInstaller>();
        builder.Services.AddSingleton<IUpdateInstaller>(updateInstaller);
        var browser = new FakeExternalBrowser();
        builder.Services.RemoveAll<IExternalBrowser>();
        builder.Services.AddSingleton<IExternalBrowser>(browser);
        // The real notifier raises actual Windows toasts: a test run used to put thousands on the developer's desktop.
        builder.Services.RemoveAll<IDesktopNotifier>();
        builder.Services.AddSingleton<IDesktopNotifier, NullDesktopNotifier>();
        configureServices?.Invoke(builder.Services);
        var app = builder.Build();
        Program.ConfigurePipeline(app);

        using (var scope = app.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ClientDbInitializer>().InitializeAsync();
        }

        // The bootstrapper picks the viewed profile itself; otherwise do it here for seed/query tests.
        if (!withStartupBootstrapper)
        {
            await UseProfileAsync(app.Services);
        }

        // Stubs go in before start: the bootstrapper's startup sweep runs inside app.StartAsync.
        configureStubs?.Invoke(wire);

        await app.StartAsync();

        // A started host is one whose startup checks are done, so a test reads their effects (the startup sweep) right
        // away; without the bootstrapper there is nothing to run them, and Start would otherwise wait forever.
        var startup = app.Services.GetRequiredService<StartupChecks>();
        if (!withStartupBootstrapper)
        {
            startup.Finish();
        }
        else if (awaitStartupChecks)
        {
            await startup.WaitAsync();
        }

        var secret = app.Services.GetRequiredService<SharedSecret>().Value;
        var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        client.DefaultRequestHeaders.Add("X-Local-Secret", secret);

        return new ClientAppHost(app, wire, dataDirectory, ownsDataDirectory, client, updateInstaller, browser);
    }

    public IServiceScope CreateScope() => Services.CreateScope();

    // A scope open on a profile other than the one being viewed - which is what every worker pass does, and the only way
    // to reach a second profile's books, session or Steam account from a test.
    public IServiceScope CreateScope(Guid profileId)
    {
        var scope = CreateScope();
        scope.ServiceProvider.GetRequiredService<ProfileScope>().SwitchTo(profileId);
        return scope;
    }

    private static async Task UseProfileAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<EnsureViewedProfileHandler>().HandleAsync();
    }

    internal async Task SeedNameAsync(Game game, string marketHashName, long nameId = 1)
    {
        using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
        db.NameIdCache.Add(new NameIdCache { Game = game, NameId = nameId, MarketHashName = marketHashName });
        await db.SaveChangesAsync();
    }

    public async Task ConfirmCurrencyAsync(Currency? currency = null, OperatorId venue = OperatorId.Tm, Guid? profileId = null)
    {
        currency ??= Currency.Usd;
        using var scope = profileId is { } id ? CreateScope(id) : CreateScope();
        var operators = scope.ServiceProvider.GetRequiredService<IOperatorRegistry>();
        var configs = scope.ServiceProvider.GetRequiredService<OperatorConfigs>();
        var config = await configs.ForAsync(operators.Get(venue));
        config.DetectCurrency(currency);
        await configs.SaveAsync(config);
        // Prime the cache so the bot uses it without a market call.
        scope.ServiceProvider.GetRequiredService<AccountCurrencyCache>().Set(venue, currency);
    }

    public async Task SetVerboseActivityAsync(bool verbose)
    {
        using var scope = CreateScope();
        var settings = scope.ServiceProvider.GetRequiredService<ISettingsStore>();
        var current = await settings.GetAsync();
        current.Update(
            current.Language, verbose, current.ActivityCollapsed, current.NotificationsEnabled, current.KeepRunningOnClose);
        await settings.SaveAsync(current);
    }

    public async Task SetMarketKeyAsync(string key = "test-market-key")
    {
        using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISecretStore>().SetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot), key);
    }

    // The Steam venue ships off and silent: until the risk is acknowledged it makes no market request at all, so anything
    // exercising the market itself has to accept first. There is no accept-without-enabling - the acknowledgement is what
    // being switched on means here.
    // Everything the Steam Market needs before it will trade: a session, the acknowledgement, and an authenticator it
    // can confirm with - every order there needs a confirmation, so readiness refuses without one.
    public async Task EnableSteamMarketAsync()
    {
        await ConnectSteamAsync();
        await AcceptSteamTermsAsync();
        await LinkSteamAsync(backupsAcknowledged: true);
        await SeedSteamSecretsAsync();
    }

    public async Task AcceptSteamTermsAsync()
    {
        using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<AcceptSteamTermsHandler>().HandleAsync();
    }

    public Task ConnectSteamAsync() => ConnectSteamAsync(SteamId);

    public async Task ConnectSteamAsync(ulong steamId, Guid? profileId = null)
    {
        // Both tokens are JWTs because both are on the wire: the stored refresh token is where the app re-derives the
        // SteamID from once the cached one is dropped, so a placeholder here would only look like a session.
        var token = FakeMobileJwt(steamId, TimeSpan.FromHours(1));
        using var scope = profileId is { } id ? CreateScope(id) : CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISteamSessionManager>().StoreSessionAsync(steamId, token, token);
    }

    private static string FakeMobileJwt(ulong steamId, TimeSpan ttl)
    {
        static string Segment(string json) =>
            Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        var exp = DateTimeOffset.UtcNow.Add(ttl).ToUnixTimeSeconds();
        return $"{Segment("""{"alg":"none"}""")}.{Segment($$"""{"sub":"{{steamId}}","exp":{{exp}}}""")}.sig";
    }

    public async Task LinkSteamAsync(ulong steamId = SteamId, bool backupsAcknowledged = false)
    {
        using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
        db.SteamAuthenticators.Add(new SteamAuthenticator
        {
            Id = SteamAuthenticator.SingletonId,
            SteamId = steamId,
            Linked = true,
            BackupsAcknowledged = backupsAcknowledged,
            LinkedAtUtc = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
    }

    public async Task SeedTradeLogAsync(string tradeOfferId, string status, string? partner = null)
    {
        using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<ITradeLogStore>().UpsertAsync(new TradeLog
        {
            TradeOfferId = tradeOfferId,
            Partner = partner,
            Status = status,
            UpdatedAt = DateTimeOffset.UtcNow,
        });
    }

    public async Task SeedSteamSecretsAsync()
    {
        using var scope = CreateScope();
        var secrets = scope.ServiceProvider.GetRequiredService<ISecretStore>();
        await secrets.SetAsync(SecretNames.SteamSharedSecret, Convert.ToBase64String(new byte[20]));
        await secrets.SetAsync(SecretNames.SteamIdentitySecret, Convert.ToBase64String(new byte[20]));
        await secrets.SetAsync(SecretNames.SteamDeviceId, "android:device-id");
        await secrets.SetAsync(SecretNames.SteamRevocationCode, "R12345");
    }

    public void SetBotRunning(bool running)
    {
        SetBotBuying(running);
        SetBotSelling(running);
    }

    public void SetBotBuying(bool buying)
    {
        using var scope = CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<IBotState>();
        if (buying)
        {
            state.StartBuying();
        }
        else
        {
            state.StopBuying();
        }
    }

    public void SetBotSelling(bool selling)
    {
        using var scope = CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<IBotState>();
        if (selling)
        {
            state.StartSelling();
        }
        else
        {
            state.StopSelling();
        }
    }

    public async Task EvaluateFirstBuyAsync(decimal knownPrice, CancellationToken cancellationToken = default)
    {
        using var scope = CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IBuyItemStore>();
        var item = (await store.ListAsync())[0];
        await scope.ServiceProvider.GetRequiredService<BuyCoordinator>().EvaluateAsync(item, knownPrice, cancellationToken);
    }

    public async Task AddPurchaseLogAsync(PurchaseLog log)
    {
        using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<IPurchaseLogStore>().AddAsync(log);
    }

    public async Task ReconcilePurchasesAsync()
    {
        using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<PurchaseReconciler>().ReconcileAsync();
    }

    public async Task RunAutoSellAsync()
    {
        using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<AutoSellCoordinator>().RunAsync();
    }

    public async Task RunAutoBidAsync()
    {
        using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<AutoBidCoordinator>().RunAsync();
    }

    public async Task<BuyItem?> GetBuyItemAsync(string marketHashName)
    {
        using var scope = CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IBuyItemStore>();
        return (await store.ListAsync()).FirstOrDefault(i => i.MarketHashName == marketHashName);
    }

    internal async Task AddBuyItemViaDbAsync(Game game, string marketHashName, decimal basePrice = 10m, decimal maxPrice = 20m, int quantity = 1, bool capped = true, Currency? currency = null)
    {
        using var scope = CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IBuyItemStore>();
        await store.AddAsync(BuyItem.Create(TmRules, game.ToString(), null, marketHashName, null, null, currency ?? Currency.Usd, basePrice, maxPrice, capped, false, 0.1m, quantity, false, null));
    }

    internal async Task AddSellItemViaDbAsync(Game game, string marketHashName, decimal basePrice = 50m, decimal minPrice = 40m, int quantity = 1, Currency? currency = null)
    {
        using var scope = CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<ISellItemStore>();
        await store.AddAsync(SellItem.Create(TmRules, game.ToString(), null, marketHashName, null, null, currency ?? Currency.Usd, basePrice, minPrice, true, false, 0.1m, quantity));
    }

    // Seeded rows belong to the venue the harness actually wires up, and a game is its sub-venue ref.
    private static OperatorRules TmRules => new(
        OperatorId.Tm, MinListingPrice: 0.5m, PriceTick: 0.01m, SupportsBuyOrders: true, SupportsSnipe: true,
        DefaultPollInterval: TimeSpan.FromSeconds(10), RequestSpacing: TimeSpan.FromMilliseconds(250));

    public void ResetStubs()
    {
        Wire.Reset();
        Browser.Clear();
    }

    /// Restores the shared host to a clean slate between tests: truncates every mapped table and rewinds the
    /// in-memory bot / update singletons. Cheaper than rebuilding the host or the SQLite schema.
    public async Task ResetStateAsync()
    {
        using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
            foreach (var entityType in db.Model.GetEntityTypes())
            {
                // Table names come from the model, never from input.
                var sql = $"DELETE FROM \"{entityType.GetTableName()}\";";
                await db.Database.ExecuteSqlRawAsync(sql);
            }
        }

        // Every per-profile book, schedule and bot state goes at once - the list this used to clear one at a time was a
        // list somebody had to remember to extend.
        Services.GetRequiredService<ProfileServices>().Clear();

        await UseProfileAsync(Services);
        Services.GetRequiredService<IBuyExecutionPolicy>().SetDryRun(false);
        Services.GetRequiredService<IConfirmationSendPolicy>().SetDryRun(false);
        foreach (var venueCache in Services.GetServices<IVenueAccountCache>())
        {
            venueCache.Clear();
        }

        UpdateInstaller.Reset();
        Services.GetRequiredService<UpdateState>().Set(null);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
        Wire.Stop();
        Wire.Dispose();
        // Clear only this host's pool (parallel-safe); ClearAllPools would evict handles owned by concurrent fixtures.
        SqliteConnection.ClearPool(new SqliteConnection($"Data Source={Path.Combine(_dataDirectory, "skinauto.db")}"));
        try
        {
            // A restart fixture shares its dir across two hosts; the caller cleans it up, not the first host to dispose.
            if (_ownsDataDirectory && Directory.Exists(_dataDirectory))
            {
                Directory.Delete(_dataDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // A pooled SQLite handle may still hold the file on Windows; the OS reclaims the temp dir later.
        }
    }
}