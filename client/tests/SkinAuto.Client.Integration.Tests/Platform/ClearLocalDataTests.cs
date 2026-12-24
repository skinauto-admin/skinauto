using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Bot.Books;
using SkinAuto.Client.Application.Bot.State;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Integration.Tests.Harness;
using System.Net;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Platform;

public sealed class ClearLocalDataTests : IntegrationTest
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";

    private static readonly ItemKey Key = new(OperatorId.Tm, Hash, "Cs2");

    [Test]
    public async Task Clear_WhileABotIsTrading_IsRefused_AndKeepsEverything()
    {
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash);
        Host.SetBotBuying(true);

        var response = await Client.PostAsync("/api/local-data/clear", null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await Host.GetBuyItemAsync(Hash), Is.Not.Null);
        }
    }

    [Test]
    public async Task Clear_TakesOrdersAndListingsOffTheMarket_ThenEmptiesEveryTable()
    {
        await Host.SetMarketKeyAsync("cleared-key");
        await Host.ConfirmCurrencyAsync();
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Hash);
        await Host.AddSellItemViaDbAsync(Game.Cs2, "AWP | Asiimov (Field-Tested)");
        await Host.SeedTradeLogAsync("offer-1", "Sent");
        using (var scope = Host.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<LiveOrderBook>().Set(Key, 4.25m, 1);
            scope.ServiceProvider.GetRequiredService<LiveSellBook>().Set(Key, 35m, 1);
        }

        Host.Wire.Given(Request.Create().WithPath("/api/v2/delete-orders").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody("""{"success":true,"deleted_orders":1}"""));
        Host.Wire.Given(Request.Create().WithPath("/api/v2/remove-all-from-sale").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody("""{"success":true,"count":1}"""));

        var response = await Client.PostAsync("/api/local-data/clear", null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/delete-orders").WithParam("key", "cleared-key")), Is.Not.Empty);
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/remove-all-from-sale").WithParam("key", "cleared-key")), Is.Not.Empty);
            // A fresh Default replaces every profile, so the app is never left with nowhere to put a row.
            foreach (var table in Tables().Where(t => t != "profiles"))
            {
                Assert.That(await RowsAsync(table), Is.Zero, table);
            }

            Assert.That(await RowsAsync("profiles"), Is.EqualTo(1));

            Assert.That(Host.Services.GetRequiredService<ProfileServices>().AllExisting<IBotState>(), Is.Empty);
        }
    }

    private IReadOnlyList<string> Tables()
    {
        using var scope = Host.CreateScope();
        return [.. scope.ServiceProvider.GetRequiredService<ClientDbContext>().Model.GetEntityTypes()
            .Select(e => e.GetTableName()).OfType<string>().Distinct()];
    }

    private async Task<int> RowsAsync(string table)
    {
        using var scope = Host.CreateScope();
        var sql = $"SELECT COUNT(*) AS \"Value\" FROM \"{table}\"";
        return await scope.ServiceProvider.GetRequiredService<ClientDbContext>().Database.SqlQueryRaw<int>(sql).SingleAsync();
    }
}