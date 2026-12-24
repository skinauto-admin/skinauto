using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Bot.Books;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Custody;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Profiles;
using System.Net;
using System.Net.Http.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Profiles;

// The delete is irreversible and the dialog says so, which only holds if nothing survives it. The guarantee is the
// cascade rather than a sweep somebody maintains: this asks the model which tables are owned instead of naming them, so
// a table added later cannot quietly start surviving a wipe.
//
// The delete itself is immediate and never waits on the market; the row goes once DeletedProfilePurge has taken its
// resting trades down, which these tests run by hand (the hosted worker that drives it is not started here).
public class ProfileDeleteTests : IntegrationTest
{
    private static readonly ItemKey Key = new(OperatorId.Tm, "AK-47 | Redline (Field-Tested)", "Cs2");

    [Test]
    public async Task DeletingAProfile_LeavesNothingOfItInAnyOwnedTable()
    {
        var kept = await ViewedAsync();
        var doomed = await AddProfileAsync("Doomed");
        await FillAsync(kept);
        await FillAsync(doomed);
        StubMarketClearing();

        (await Client.DeleteAsync($"/api/profiles/{doomed}")).EnsureSuccessStatusCode();
        await PurgeAsync();

        using (Assert.EnterMultipleScope())
        {
            foreach (var table in OwnedTables())
            {
                Assert.That(await RowsAsync(table, doomed), Is.Zero, table);

                // Without this the assertion above would pass on a table nothing ever wrote to.
                Assert.That(await RowsAsync(table, kept), Is.GreaterThan(0), table);
            }
        }
    }

    // The one value in a deleted profile nobody can recover: without it the user has lost mobile-authenticator control
    // of that Steam account, which is why the confirm dialog offers a backup first.
    [Test]
    public async Task DeletingAProfile_TakesItsRevocationCodeWithIt()
    {
        var doomed = await AddProfileAsync("Doomed");
        await FillAsync(doomed);
        StubMarketClearing();

        await Client.DeleteAsync($"/api/profiles/{doomed}");
        await PurgeAsync();

        Assert.That(await SecretRowsAsync(doomed, SecretNames.SteamRevocationCode), Is.Zero);
    }

    [Test]
    public async Task DeletingAProfileWhoseBotIsRunning_IsRefused_AndKeepsIt()
    {
        var doomed = await AddProfileAsync("Doomed");
        using (var scope = Host.CreateScope(doomed))
        {
            scope.ServiceProvider.GetRequiredService<IBotState>().StartSelling();
        }

        var response = await Client.DeleteAsync($"/api/profiles/{doomed}");
        var profiles = await Client.GetFromJsonAsync<IReadOnlyList<ProfileResponse>>("/api/profiles");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Stop"));
            Assert.That(profiles!.Select(p => p.Id), Does.Contain(doomed));
        }
    }

    [Test]
    public async Task DeletingAProfile_HidesItAtOnce_WithoutWaitingOnTheMarket()
    {
        var doomed = await AddProfileAsync("Doomed");
        await FillAsync(doomed);

        var response = await Client.DeleteAsync($"/api/profiles/{doomed}");
        var profiles = await Client.GetFromJsonAsync<IReadOnlyList<ProfileResponse>>("/api/profiles");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(profiles!.Select(p => p.Id), Does.Not.Contain(doomed));
            Assert.That(Host.Wire.LogEntries, Is.Empty);
        }
    }

    [Test]
    public async Task Purge_TakesTheDeletedProfilesOrdersAndListingsOffTheMarket_ThenRemovesIt()
    {
        var doomed = await AddProfileAsync("Doomed");
        await FillAsync(doomed);
        StubMarketClearing();
        await Client.DeleteAsync($"/api/profiles/{doomed}");

        await PurgeAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/delete-orders").WithParam("key", "market-key")), Is.Not.Empty);
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/remove-all-from-sale").WithParam("key", "market-key")), Is.Not.Empty);
            Assert.That(await ProfileRowsAsync(doomed), Is.Zero);
        }
    }

    [Test]
    public async Task Purge_WhileTheMarketIsDown_KeepsTheDeletedProfile_AndFinishesOnceItAnswers()
    {
        var doomed = await AddProfileAsync("Doomed");
        await FillAsync(doomed);
        Host.Wire.Given(Request.Create().WithPath("/api/v2/delete-orders").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(522));
        await Client.DeleteAsync($"/api/profiles/{doomed}");

        await PurgeAsync();
        var keptWhileDown = await ProfileRowsAsync(doomed);
        Host.Wire.Reset();
        StubMarketClearing();
        await PurgeAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(keptWhileDown, Is.EqualTo(1));
            Assert.That(await ProfileRowsAsync(doomed), Is.Zero);
        }
    }

    [Test]
    public async Task Purge_OfAProfileWhoseTradesAreAlreadyCleared_NeedsNoMarket()
    {
        var doomed = await AddProfileAsync("Doomed");
        await FillAsync(doomed);
        using (var scope = Host.CreateScope(doomed))
        {
            await scope.ServiceProvider.GetRequiredService<TradeClearance>().ClearAsync();
        }

        await Client.DeleteAsync($"/api/profiles/{doomed}");
        await PurgeAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Host.Wire.LogEntries, Is.Empty);
            Assert.That(await ProfileRowsAsync(doomed), Is.Zero);
        }
    }

    [Test]
    public async Task ADeletedProfilesName_IsFreeAtOnce_EvenBeforeItIsPurged()
    {
        var doomed = await AddProfileAsync("Doomed");
        await FillAsync(doomed);
        await Client.DeleteAsync($"/api/profiles/{doomed}");

        var response = await Client.PostAsJsonAsync("/api/profiles", new { Name = "Doomed" });

        Assert.That(response.IsSuccessStatusCode, Is.True);
    }

    private void StubMarketClearing()
    {
        Host.Wire.Given(Request.Create().WithPath("/api/v2/delete-orders").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody("""{"success":true,"deleted_orders":1}"""));
        Host.Wire.Given(Request.Create().WithPath("/api/v2/remove-all-from-sale").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody("""{"success":true,"count":1}"""));
    }

    private async Task PurgeAsync()
    {
        using var scope = Host.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DeletedProfilePurge>().RunAsync();
    }

    private async Task<int> ProfileRowsAsync(Guid profileId) =>
        await CountAsync("SELECT COUNT(*) AS \"Value\" FROM \"profiles\" WHERE \"Id\" = {0}", profileId);

    private async Task FillAsync(Guid profileId)
    {
        using var scope = Host.CreateScope(profileId);
        var services = scope.ServiceProvider;
        var registry = services.GetRequiredService<IOperatorRegistry>();
        var rules = registry.Get(OperatorId.Tm).Rules;

        var buy = BuyItem.Create(
            rules, "cs2", "Redline", Key.MarketHashName, null, null, Currency.Usd,
            4.25m, 6m, capped: true, undercut: false, priceStep: 0.01m, quantity: 1, snipeEnabled: false, snipePrice: null);
        await services.GetRequiredService<IBuyItemStore>().AddAsync(buy);

        var sell = SellItem.Create(
            rules, "cs2", "Asiimov", "AWP | Asiimov (Field-Tested)", null, null, Currency.Usd,
            35m, 30m, capped: true, undercut: false, priceStep: 0.05m, quantity: 1);
        await services.GetRequiredService<ISellItemStore>().AddAsync(sell);

        await services.GetRequiredService<IPurchaseLogStore>()
            .AddAsync(PurchaseLog.CreateFill(Key, 10m, Currency.Usd, 123, DateTimeOffset.UtcNow));

        await services.GetRequiredService<ITradeLogStore>().UpsertAsync(new TradeLog
        {
            TradeOfferId = $"offer-{profileId:N}",
            Status = "Sent",
            UpdatedAt = DateTimeOffset.UtcNow,
        });

        await services.GetRequiredService<OutstandingDeliveries>()
            .RememberAsync([987654321L], new TradeOfferId($"offer-{profileId:N}"), DateTimeOffset.UtcNow);

        var secrets = services.GetRequiredService<ISecretStore>();
        await secrets.SetAsync(SecretNames.SteamRevocationCode, "R12345");
        await secrets.SetAsync(SecretNames.OperatorSecret(OperatorId.Tm, SecretNames.ApiKeySlot), "market-key");

        // Both venue config tables, because both used to survive a "clear all local data" on a hand-written list.
        var configs = services.GetRequiredService<OperatorConfigs>();
        foreach (var venue in new[] { OperatorId.Tm, OperatorId.Steam })
        {
            var config = await configs.ForAsync(registry.Get(venue));
            config.DetectCurrency(Currency.Usd);
            await configs.SaveAsync(config);
        }

        var db = services.GetRequiredService<ClientDbContext>();
        db.SteamAuthenticators.Add(SteamAuthenticator.Link(76561198000000001UL, backupsAcknowledged: true, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
    }

    private IReadOnlyList<string> OwnedTables()
    {
        using var scope = Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
        return [.. db.Model.GetEntityTypes()
            .Where(e => e.FindProperty(ClientDbContext.OwnerColumn) is not null)
            .Select(e => e.GetTableName()!)
            .Distinct()];
    }

    private async Task<int> RowsAsync(string table, Guid profileId) =>
        await CountAsync($"SELECT COUNT(*) AS \"Value\" FROM \"{table}\" WHERE \"{ClientDbContext.OwnerColumn}\" = {{0}}", profileId);

    private async Task<int> SecretRowsAsync(Guid profileId, string name) =>
        await CountAsync(
            $"SELECT COUNT(*) AS \"Value\" FROM \"protected_secrets\" WHERE \"{ClientDbContext.OwnerColumn}\" = {{0}} AND \"Name\" = {{1}}",
            profileId, name);

    private async Task<int> CountAsync(string sql, params object[] parameters)
    {
        using var scope = Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();
        return await db.Database.SqlQueryRaw<int>(sql, parameters).SingleAsync();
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