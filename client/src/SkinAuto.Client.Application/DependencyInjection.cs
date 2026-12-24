using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SkinAuto.Client.Application.Bot.Books;
using SkinAuto.Client.Application.Bot.Commands;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Bot.Queries;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Buying.Commands;
using SkinAuto.Client.Application.Buying.Queries;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Operators.Commands;
using SkinAuto.Client.Application.Operators.Queries;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Application.Profiles.Commands;
using SkinAuto.Client.Application.Profiles.Queries;
using SkinAuto.Client.Application.Selling.Commands;
using SkinAuto.Client.Application.Selling.Queries;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Application.Settings.Commands;
using SkinAuto.Client.Application.Settings.Queries;
using SkinAuto.Client.Application.Startup;
using SkinAuto.Client.Application.Updates;

namespace SkinAuto.Client.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddClientApplication(this IServiceCollection services)
    {
        // The host registers the system clock too; whoever gets there first wins and they are the same instance.
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IUiNotifier, NullUiNotifier>();
        services.TryAddSingleton<IDesktopNotifier, NullDesktopNotifier>();
        services.TryAddSingleton<ITrayIcon, NullTrayIcon>();

        services.AddProfileScoping();

        return services
            .AddSingleton(sp =>
            {
                var update = new UpdateState();
                update.Changed += () => sp.GetRequiredService<IUiNotifier>().UpdateChanged();
                return update;
            })
            .AddSingleton<StartupChecks>()
            .AddSingleton<ProfilePurgeSignal>()
            .AddSingleton<TradingActivity>()
            // Every one of these was a singleton when an account had one profile. They are per profile now, so two
            // profiles cannot share a ledger, a schedule or a bot's running state.
            .AddPerProfile<IBotState>((sp, profileId) =>
            {
                // The state tells the UI it changed, rather than the UI holding one state and waiting. With a bot state
                // per profile there is no single one for a singleton notifier to subscribe to.
                var state = new BotState();
                var notifier = sp.GetRequiredService<IUiNotifier>();
                state.Changed += () => notifier.BotStatusChanged(profileId);

                // The tray shows one icon for every profile at once, so each profile's state has to tell the aggregate
                // when it moves. Resolved lazily: this factory runs while the provider is still building the singleton.
                var activity = sp.GetRequiredService<TradingActivity>();
                state.Changed += activity.Reevaluate;
                return state;
            })
            .AddPerProfile((sp, _) => new AccountCurrencyCache(sp.GetRequiredService<TimeProvider>()))
            .AddPerProfile((sp, _) => new InventoryRefreshThrottle(sp.GetRequiredService<TimeProvider>()))
            .AddPerProfile<SimulatedOrderBook>()
            .AddPerProfile<LiveOrderBook>()
            .AddPerProfile<LastKnownBalances>()
            .AddPerProfile<SimulatedSellBook>()
            .AddPerProfile<LiveSellBook>()
            .AddPerProfile<SellQueuePositions>()
            .AddPerProfile<SeenListings>()
            .AddPerProfile<BuyGate>()
            .AddPerProfile<PresenceState>()
            .AddPerProfile<VenueCurrencyState>()
            .AddPerProfile<SelfHandledConfirmations>()
            .AddPerProfile<SettledPurchases>()
            .AddPerProfile<RestingTradeCoverage>()
            .AddPerProfile((sp, _) => new ItemRefreshSchedule(sp.GetRequiredService<TimeProvider>()))
            .AddPerProfile((sp, _) => new RepriceCooldown(sp.GetRequiredService<TimeProvider>()))
            // It opens its own scopes, so it gets a factory bound to its profile rather than the root one.
            .AddPerProfile((sp, profileId) =>
                new InventorySync(new ProfileScopeFactory(sp.GetRequiredService<IServiceScopeFactory>(), profileId)))
            .AddPerProfile((sp, profileId) => new OperatorStatusCache(
                new ProfileScopeFactory(sp.GetRequiredService<IServiceScopeFactory>(), profileId), sp.GetRequiredService<TimeProvider>()))
            .AddScoped<ProfileMarketTeardown>()
            .AddScoped<DeletedProfilePurge>()
            .AddScoped<TradeClearance>()
            .AddScoped<ShutdownTeardown>()
            .AddScoped<IOperatorRegistry, OperatorRegistry>()
            .AddScoped<OperatorConfigs>()
            .AddScoped<ItemPresenter>()
            .AddScoped<CheckForUpdateHandler>()
            .AddScoped<EnsureViewedProfileHandler>()
            .AddScoped<GetOperatorHandler>()
            .AddScoped<OperatorStatusCheck>()
            .AddScoped<ListOperatorsHandler>()
            .AddScoped<ResolveOperatorHandler>()
            .AddScoped<UpdateOperatorSettingsHandler>()
            .AddScoped<UpdateSteamSettingsHandler>()
            .AddScoped<AcceptSteamTermsHandler>()
            .AddScoped<GetSettingsHandler>()
            .AddScoped<UpdateSettingsHandler>()
            .AddScoped<DismissOnboardingHandler>()
            .AddScoped<SetApiKeyHandler>()
            .AddScoped<ClearLocalDataHandler>()
            .AddScoped<AccountCurrencySync>()
            .AddScoped<BuyCoordinator>()
            .AddScoped<AutoBidCoordinator>()
            .AddScoped<AutoSellCoordinator>()
            .AddScoped<OrphanedTradeReconciler>()
            .AddScoped<ConfirmationCoordinator>()
            .AddScoped<DeliveryCoordinator>()
            .AddScoped<ReceiveCoordinator>()
            .AddScoped<OutstandingDeliveries>()
            .AddScoped<ProfileLabel>()
            .AddScoped<TradeNotifier>()
            .AddScoped<OperatorScanner>()
            .AddScoped<PurchaseReconciler>()
            .AddScoped<BotStatusReader>()
            .AddScoped<BotStartPreflight>()
            .AddScoped<StartBuyingHandler>()
            .AddScoped<StopBuyingHandler>()
            .AddScoped<StartSellingHandler>()
            .AddScoped<StopSellingHandler>()
            .AddScoped<GetBotStatusHandler>()
            .AddScoped<SetDryRunHandler>()
            .AddScoped<GetPurchaseLogHandler>()
            .AddScoped<ListBuyItemsHandler>()
            .AddScoped<GetBuyMarketHandler>()
            .AddScoped<GetItemInfoHandler>()
            .AddScoped<AddBuyItemHandler>()
            .AddScoped<UpdateBuyItemHandler>()
            .AddScoped<RemoveBuyItemHandler>()
            .AddScoped<ClearBuyItemsHandler>()
            .AddScoped<ExportBuyItemsHandler>()
            .AddScoped<ImportBuyItemsHandler>()
            .AddScoped<OpenMarketLinkHandler>()
            .AddScoped<ListSellItemsHandler>()
            .AddScoped<GetSellMarketHandler>()
            .AddScoped<GetInventoryHandler>()
            .AddScoped<AddSellItemHandler>()
            .AddScoped<UpdateSellItemHandler>()
            .AddScoped<RemoveSellItemHandler>()
            .AddScoped<ClearSellItemsHandler>()
            .AddScoped<ExportSellItemsHandler>()
            .AddScoped<ImportSellItemsHandler>()
            .AddScoped<ListProfilesHandler>()
            .AddScoped<AddProfileHandler>()
            .AddScoped<RenameProfileHandler>()
            .AddScoped<DeleteProfileHandler>()
            .AddScoped<ViewProfileHandler>();
    }
}