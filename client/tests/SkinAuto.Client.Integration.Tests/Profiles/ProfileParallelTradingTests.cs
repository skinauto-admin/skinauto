using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Profiles;
using System.Net.Http.Json;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Profiles;

// Every profile trades at once, so the interesting case is two of them wanting the same skin at the same moment. Nothing
// about that is a conflict - two Steam accounts buying the same item is the ordinary reason to run two profiles - and
// everything that treats one profile's row as the account's would show up here as a dropped write or a refused insert.
public class ProfileParallelTradingTests : IntegrationTest
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";

    [Test]
    public async Task TwoProfilesBuyingTheSameSkinAtOnce_EachLogItsOwnFillAndNobodyElsesc()
    {
        await Host.SeedNameAsync(Game.Cs2, Hash);
        var first = await ViewedAsync();
        var second = await AddProfileAsync("Second");
        await ReadyToBuyAsync(first);
        await ReadyToBuyAsync(second);
        StubBuy();

        await Task.WhenAll(EvaluateAsync(first), EvaluateAsync(second));

        using (Assert.EnterMultipleScope())
        {
            // One each, not two in one and none in the other: the fill dedupe is per profile, and both orders came back
            // with the same market id.
            Assert.That(await PurchasesAsync(first), Has.Exactly(1).Matches<PurchaseLog>(p => p.Status == PurchaseStatus.Purchased));
            Assert.That(await PurchasesAsync(second), Has.Exactly(1).Matches<PurchaseLog>(p => p.Status == PurchaseStatus.Purchased));
        }
    }

    // The constraint that used to make this impossible was unique on (venue, hash) across the whole account, so the
    // second profile's insert failed outright - two accounts selling the same skin is the ordinary case.
    [Test]
    public async Task TwoProfiles_CanListTheSameSkinForSale()
    {
        var first = await ViewedAsync();
        var second = await AddProfileAsync("Second");

        await ListForSaleAsync(first);
        await ListForSaleAsync(second);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await SellItemsAsync(first), Has.Count.EqualTo(1));
            Assert.That(await SellItemsAsync(second), Has.Count.EqualTo(1));
        }
    }

    // Trading in one profile must not move another's ledger: the books are what the bot cancels and reprices against.
    [Test]
    public async Task OneProfileTrading_LeavesTheOtherProfilesLedgerEmpty()
    {
        await Host.SeedNameAsync(Game.Cs2, Hash);
        var first = await ViewedAsync();
        var second = await AddProfileAsync("Second");
        await ReadyToBuyAsync(first);
        await ReadyToBuyAsync(second);
        StubBuy();

        await EvaluateAsync(first);

        Assert.That(await PurchasesAsync(second), Is.Empty);
    }

    // The detected currency used to live in one process-wide cache keyed by venue alone, so whichever profile detected
    // last answered for both - and a EUR wallet priced as USD spends real money.
    [Test]
    public async Task EachProfile_KeepsItsOwnAccountCurrency()
    {
        var first = await ViewedAsync();
        var second = await AddProfileAsync("Second");

        await Host.ConfirmCurrencyAsync(Currency.Usd, profileId: first);
        await Host.ConfirmCurrencyAsync(Currency.Eur, profileId: second);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await CurrencyAsync(first), Is.EqualTo(Currency.Usd));
            Assert.That(await CurrencyAsync(second), Is.EqualTo(Currency.Eur));
        }
    }

    private async Task<Currency?> CurrencyAsync(Guid profileId)
    {
        using var scope = Host.CreateScope(profileId);
        var venue = scope.ServiceProvider.GetRequiredService<IOperatorRegistry>().Get(OperatorId.Tm);
        return await scope.ServiceProvider.GetRequiredService<AccountCurrencySync>().EnsureAsync(venue);
    }

    private void StubBuy() =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/buy").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { success = true, id = "11868676085" })));

    private async Task ReadyToBuyAsync(Guid profileId)
    {
        await Host.ConfirmCurrencyAsync(profileId: profileId);
        using var scope = Host.CreateScope(profileId);
        var services = scope.ServiceProvider;
        var registry = services.GetRequiredService<IOperatorRegistry>();
        await services.GetRequiredService<ISecretStore>()
            .SetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot), "market-key");

        var item = BuyItem.Create(
            registry.Get(OperatorId.Tm).Rules, "cs2", "Redline", Hash, null, null, Currency.Usd,
            10m, 100m, capped: true, undercut: false, priceStep: 0.1m, quantity: 1, snipeEnabled: true, snipePrice: 100m);
        await services.GetRequiredService<IBuyItemStore>().AddAsync(item);
        services.GetRequiredService<SkinAuto.Client.Application.Bot.State.IBotState>().StartBuying();
    }

    private async Task ListForSaleAsync(Guid profileId)
    {
        using var scope = Host.CreateScope(profileId);
        var services = scope.ServiceProvider;
        var rules = services.GetRequiredService<IOperatorRegistry>().Get(OperatorId.Tm).Rules;
        var item = SellItem.Create(
            rules, "cs2", "Redline", Hash, null, null, Currency.Usd,
            35m, 30m, capped: true, undercut: false, priceStep: 0.05m, quantity: 1);
        await services.GetRequiredService<ISellItemStore>().AddAsync(item);
    }

    private async Task EvaluateAsync(Guid profileId)
    {
        using var scope = Host.CreateScope(profileId);
        var item = (await scope.ServiceProvider.GetRequiredService<IBuyItemStore>().ListAsync())[0];
        await scope.ServiceProvider.GetRequiredService<BuyCoordinator>().EvaluateAsync(item, knownPrice: 50m);
    }

    private async Task<IReadOnlyList<PurchaseLog>> PurchasesAsync(Guid profileId)
    {
        using var scope = Host.CreateScope(profileId);
        return await scope.ServiceProvider.GetRequiredService<IPurchaseLogStore>().ListRecentAsync(50);
    }

    private async Task<IReadOnlyList<SellItem>> SellItemsAsync(Guid profileId)
    {
        using var scope = Host.CreateScope(profileId);
        return await scope.ServiceProvider.GetRequiredService<ISellItemStore>().ListAsync();
    }

    private async Task<Guid> AddProfileAsync(string name)
    {
        var added = await (await Client.PostAsJsonAsync("/api/profiles", new { Name = name })).Content
            .ReadFromJsonAsync<ProfileResponse>();
        return added!.Id;
    }

    private async Task<Guid> ViewedAsync() =>
        (await Client.GetFromJsonAsync<IReadOnlyList<ProfileResponse>>("/api/profiles"))!.Single(p => p.Viewed).Id;
}