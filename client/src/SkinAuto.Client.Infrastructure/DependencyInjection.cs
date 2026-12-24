using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Infrastructure.Accounts;
using SkinAuto.Client.Infrastructure.Http;
using SkinAuto.Client.Infrastructure.Notifications;
using SkinAuto.Client.Infrastructure.Operators;
using SkinAuto.Client.Infrastructure.Operators.Steam;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Infrastructure.Platform;
using SkinAuto.Client.Infrastructure.Platform.Tray;
using SkinAuto.Client.Infrastructure.Profiles;
using SkinAuto.Client.Infrastructure.Security;
using SkinAuto.Client.Infrastructure.Startup;
using SkinAuto.Client.Infrastructure.Steam;
using SkinAuto.Client.Infrastructure.Updates;
using System.Runtime.Versioning;

namespace SkinAuto.Client.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddClientInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string dataDirectory)
    {
        Directory.CreateDirectory(dataDirectory);

        services.AddMemoryCache();
        services.AddSingleton<ActiveProfileStore>();

        services.AddDbContext<ClientDbContext>(options =>
            options.UseSqlite($"Data Source={Path.Combine(dataDirectory, "skinauto.db")}"));

        services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDirectory, "keys")))
            .SetApplicationName("SkinAuto.Client");

        services.AddOptions<UpdateOptions>().Bind(configuration.GetSection(UpdateOptions.SectionName));

        services.AddScoped<ClientDbInitializer>();
        services.AddScoped<ISettingsStore, SettingsStore>();
        // Registered under their own names as well: OperatorConfigs picks one out of the set by venue, but an adapter
        // that needs its own table must ask for it by type - see the comment on TmClient.
        services.AddScoped<TmConfigStore>();
        services.AddScoped<SteamMarketConfigStore>();
        services.AddScoped<IOperatorConfigStore>(sp => sp.GetRequiredService<TmConfigStore>());
        services.AddScoped<IOperatorConfigStore>(sp => sp.GetRequiredService<SteamMarketConfigStore>());
        services.AddScoped<ISteamTradingConsent>(sp => sp.GetRequiredService<SteamMarketConfigStore>());
        services.AddScoped<ISecretStore, ProtectedSecretStore>();
        services.AddProfileScoping();
        services.AddScoped<IProfileStore, ProfileStore>();
        services.AddSingleton<IViewedProfile>(sp => new ViewedProfile(sp.GetRequiredService<ActiveProfileStore>()));
        services.AddScoped<ILocalDataReset, LocalDataReset>();
        services.AddSingleton<IExternalBrowser, SystemBrowser>();
        services.AddScoped<IUpdateInstaller, VelopackUpdateInstaller>();

        services.AddBotEngine(configuration);

        // After the trading workers: hosts stop in reverse, so the startup sweep is stopped before they and the teardown
        // run - it is never still cancelling orders while the teardown cancels the same ones.
        services.AddHostedService<StartupBootstrapper>();
        services.AddHostedService<UpdateCheckWorker>();

        return services;
    }

    public static IServiceCollection AddBotEngine(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IBuyItemStore, BuyItemStore>();
        services.AddScoped<ISellItemStore, SellItemStore>();
        services.AddScoped<IPurchaseLogStore, PurchaseLogStore>();
        services.AddScoped<INameIdCacheStore, NameIdCacheStore>();
        services.AddScoped<ITradeLogStore, TradeLogStore>();
        services.AddScoped<IDeliveryAttemptStore, DeliveryAttemptStore>();

        var tmLimiter = new OperatorRateLimiters(TmHosts.RequestInterval);
        foreach (var game in Enum.GetValues<Game>())
        {
            var configured = game;
            var baseUrl = configuration[$"Market:BaseUrl:{configured}"] is { Length: > 0 } marketOverride
                ? new Uri(marketOverride)
                : TmHosts.ApiBaseUrl(configured);
            var marketClient = services.AddHttpClient(TmApiFactory.ClientName(configured), http =>
            {
                http.BaseAddress = baseUrl;
                http.Timeout = Timeout.InfiniteTimeSpan;
            });
            marketClient.AddResilienceHandler($"market-{configured}", TmResiliencePolicy.Configure);
            marketClient.AddHttpMessageHandler(() => new RateLimitingHandler(tmLimiter));
            marketClient.AddHttpLogging();
        }

        services.AddSingleton<TmApiFactory>();
        services.AddScoped<ITmClient, TmClient>();
        services.AddScoped<IOperator, TmOperator>();

        var steamBaseUrl = configuration["Steam:BaseUrl"] is { Length: > 0 } steamOverride
            ? steamOverride
            : "https://steamcommunity.com";
        services.AddHttpClient<SteamCommunityClient>(http => http.BaseAddress = new Uri(steamBaseUrl))
            // We set the steamLoginSecure cookie by hand from the mobile session; disable the cookie container.
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false })
            .AddHttpLogging()
            .AddStandardResilienceHandler();
        // Custody is per profile from here down: two profiles are two Steam accounts, and one cached session, token or
        // pending link shared between them would sign trades on the wrong account.
        services.AddPerProfile<ISteamTokenProvider>((sp, profileId) =>
            new SteamTokenProvider(sp.GetRequiredService<ISteamSessionManager>()));

        // The Steam Community Market, which is a venue rather than custody. Same host, its own client: redirects are
        // off because the Steam Market probes found /market/ bounces between itself and the eligibility gate forever, and its own rate
        // limiter because Steam answers roughly 171 reads a minute where TM deletes a key over five a second.
        var steamMarketLimiter = new OperatorRateLimiters(SteamMarketBudget.RequestInterval, SteamMarketBudget.EndpointClass);
        services.AddHttpClient<SteamMarketClient>(http =>
            {
                http.BaseAddress = new Uri(steamBaseUrl);
                // Measured, not defensive: every market form POST is refused without both of these, and a missing Referer
                // comes back as 400 "Session mismatch" — which reads like a bad sessionid and is not.
                http.DefaultRequestHeaders.Referrer = new Uri($"{steamBaseUrl.TrimEnd('/')}/market/");
                http.DefaultRequestHeaders.Add("Origin", steamBaseUrl.TrimEnd('/'));
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false })
            // Outside the limiter, so the extra request passing Steam's eligibility gate is spaced like any other.
            .AddHttpMessageHandler(sp => new SteamEligibilityHandler(
                sp.GetRequiredService<SteamEligibilityCache>(), sp.GetRequiredService<ILogger<SteamEligibilityHandler>>()))
            .AddHttpMessageHandler(() => new RateLimitingHandler(steamMarketLimiter))
            .AddHttpLogging()
            .AddStandardResilienceHandler();
        // The wallet is one account's balance, tick and fee split, so it belongs to the profile holding that account.
        // The eligibility verdict is keyed by SteamID instead: the only code that ever sees one is the shared handler
        // above, which has no profile to ask for.
        services.AddPerProfile<SteamWalletCache>();
        services.AddSingleton<SteamEligibilityCache>();
        // An icon hash belongs to the item, not to an account, so one cache serves every profile.
        services.AddSingleton<SteamIconCache>();
        services.AddSingleton<IVenueAccountCache>(sp => sp.GetRequiredService<SteamEligibilityCache>());
        services.AddScoped<SteamMarketSession>();
        services.AddScoped<SteamBuyOrders>();
        services.AddScoped<SteamSnipes>();
        services.AddScoped<SteamListings>();
        services.AddScoped<ISteamItemFactsStore, SteamItemFactsStore>();
        services.AddScoped<IOperator, SteamOperator>();

        var steamApiBaseUrl = configuration["Steam:ApiBaseUrl"] is { Length: > 0 } steamApiOverride
            ? steamApiOverride
            : "https://api.steampowered.com";
        services.AddHttpClient<Steam.Auth.SteamAuthClient>(http => http.BaseAddress = new Uri(steamApiBaseUrl))
            .AddHttpLogging()
            .AddStandardResilienceHandler();
        services.AddHttpClient<SteamWebApiClient>(http => http.BaseAddress = new Uri(steamApiBaseUrl))
            .AddHttpLogging()
            .AddStandardResilienceHandler();
        services.AddSingleton<LinkedSteamAccounts>();
        services.AddPerProfile<ISteamSessionManager>((sp, profileId) =>
            new SteamSessionManager(ScopesFor(sp, profileId), sp.GetRequiredService<ILogger<SteamSessionManager>>()));
        services.AddPerProfile<ISteamAuthenticator>((sp, profileId) =>
            new SteamAuthenticatorService(
                ScopesFor(sp, profileId),
                sp.GetRequiredService<ISteamSessionManager>(),
                sp.GetRequiredService<IUiNotifier>(),
                sp.GetRequiredService<LinkedSteamAccounts>(),
                profileId));
        // Account-wide from v3 on, not per profile: one file holds every profile, and an import creates the profiles it
        // describes. It opens its own scope per profile instead of being handed one.
        services.AddScoped<IDeviceBackupService, DeviceBackupService>();
        services.AddScoped<ISteamConfirmations, SteamConfirmations>();
        services.AddScoped<ISteamTradeOffers, SteamTradeOffers>();
#if DEBUG
        services.AddSingleton<IConfirmationSendPolicy, ToggleableConfirmationPolicy>();
#else
        services.AddSingleton<IConfirmationSendPolicy, LiveConfirmationPolicy>();
#endif

        services.AddSingleton<IDesktopNotifier, DesktopNotifier>();

        // Windows is the only platform with a tray we can drive: Photino has none anywhere, GNOME needs a user-installed
        // extension before an icon appears at all, and macOS would mean synthesising an Objective-C class. Everywhere
        // else the Application layer's NullTrayIcon stands, and the settings screen hides the toggle off IsSupported
        // rather than testing the OS in the frontend.
        if (OperatingSystem.IsWindows())
        {
            services.AddWindowsTrayIcon();
        }

        services.AddSingleton<TmFeed>();
        services.AddScoped<NameDictionarySeeder>();
#if DEBUG
        services.AddSingleton<IBuyExecutionPolicy, ToggleableBuyPolicy>();
#else
        services.AddSingleton<IBuyExecutionPolicy, LiveBuyPolicy>();
#endif

        services.AddSingleton<ProfileRuntimes>();

        // The default 5s is not enough to unwind an in-flight venue pass and then take every profile's listings and
        // orders back down on close, retries included; a cancelled shutdown would leave them resting on a real account.
        // The window is gone and a new launch is free to open by then, so the wait costs nobody anything.
        services.Configure<HostOptions>(options => options.ShutdownTimeout = TradeTeardownWorker.Budget + TimeSpan.FromSeconds(30));

        // Ahead of the trading workers: the host stops in reverse, so this runs after their in-flight passes unwind.
        services.AddHostedService<TradeTeardownWorker>();
        services.AddHostedService<DeletedProfilePurgeWorker>();
        services.AddHostedService<NameDictionaryWorker>();
        services.AddHostedService<OperatorFeedWorker>();
        services.AddHostedService<OperatorPollWorker>();
        services.AddHostedService<AutoBidWorker>();
        services.AddHostedService<AutoSellWorker>();
        services.AddHostedService<OperatorPresenceWorker>();
        services.AddHostedService<PurchaseReconcileWorker>();
        services.AddHostedService<ConfirmationPollWorker>();
        services.AddHostedService<DeliveryPollWorker>();

        return services;
    }

    // Scopes already open on the owning profile. The root factory would open on whichever profile is being viewed, which
    // for a Steam session means reading another account's refresh token.
    private static ProfileScopeFactory ScopesFor(IServiceProvider services, Guid profileId) =>
        new(services.GetRequiredService<IServiceScopeFactory>(), profileId);

    [SupportedOSPlatform("windows")]
    private static void AddWindowsTrayIcon(this IServiceCollection services) =>
        services.AddSingleton<ITrayIcon>(sp => new WindowsTrayIcon(
            Path.Combine(AppContext.BaseDirectory, "icon-running.ico"),
            Path.Combine(AppContext.BaseDirectory, "icon.ico"),
            sp.GetRequiredService<ILogger<WindowsTrayIcon>>()));
}