using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Bot;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Bot;

public class BotControlTests : IntegrationTest
{
    private void StubTest(bool success = true, bool userToken = true, bool tradeCheck = true, bool noTempBan = true, bool steamApiKey = true)
    {
        var body = JsonSerializer.Serialize(new
        {
            success,
            status = new
            {
                user_token = userToken,
                trade_check = tradeCheck,
                site_online = true,
                site_notmpban = noTempBan,
                steam_web_api_key = steamApiKey,
            },
        });
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/test").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(body));
    }

    private async Task<BotStatusResponse?> SetDryRun(bool enabled) =>
        await (await Client.PostAsJsonAsync("/api/bot/dry-run", new { Enabled = enabled })).Content.ReadFromJsonAsync<BotStatusResponse>();

    // Both of these leak their C# shape if sent raw: OperatorId is an enum and arrives as 1, so the venue label resolves
    // to the literal key "operators.1.name"; Currency is a record and arrives as an object, which the money formatter
    // throws on. Neither is catchable at the type level - the client declares both as strings either way - so this reads
    // the raw JSON, which a typed deserialise would paper over.
    [Test]
    public async Task BotStatus_SendsEachVenueTotalsOperatorAndCurrencyAsNames()
    {
        using (var scope = Host.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IPurchaseLogStore>().AddAsync(
                PurchaseLog.Create(
                    new ItemKey(OperatorId.Tm, "AUG | Sweeper (Minimal Wear)", "Cs2"),
                    0.026m,
                    Currency.Usd,
                    "sold-1",
                    PurchaseStatus.Sold,
                    DateTimeOffset.UtcNow));
        }

        var body = await (await Client.GetAsync("/api/bot/status")).Content.ReadAsStringAsync();
        var today = JsonDocument.Parse(body).RootElement.GetProperty("today");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(today.GetArrayLength(), Is.EqualTo(1));
            Assert.That(today[0].GetProperty("operator").ValueKind, Is.EqualTo(JsonValueKind.String));
            Assert.That(today[0].GetProperty("operator").GetString(), Is.EqualTo("tm"));
            Assert.That(today[0].GetProperty("currency").ValueKind, Is.EqualTo(JsonValueKind.String));
            Assert.That(today[0].GetProperty("currency").GetString(), Is.EqualTo("usd"));
            Assert.That(today[0].GetProperty("sales").GetInt32(), Is.EqualTo(1));
            Assert.That(today[0].GetProperty("earned").GetDecimal(), Is.EqualTo(0.026m));
        }
    }

    [Test]
    public async Task StartBuying_InDryRun_SkipsPreflight_AndRuns()
    {
        await SetDryRun(true);

        var response = await Client.PostAsync("/api/bot/buying/start", null);
        var status = await response.Content.ReadFromJsonAsync<BotStatusResponse>();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(status!.Buying, Is.True);
        Assert.That(status.DryRun, Is.True);
    }

    [Test]
    public async Task StartBuying_LeavesSellingOff()
    {
        await SetDryRun(true);

        var status = await (await Client.PostAsync("/api/bot/buying/start", null)).Content.ReadFromJsonAsync<BotStatusResponse>();

        Assert.That(status!.Buying, Is.True);
        Assert.That(status.Selling, Is.False);
    }
    // A venue the user has not set up at all is the Steam-only case, and it is the whole point of the refactor: start
    // is about custody, not about any one market.
    [Test]
    public async Task StartBuying_Live_NoVenueConfigured_Runs()
    {
        await Host.ConnectSteamAsync();

        var response = await Client.PostAsync("/api/bot/buying/start", null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await Client.GetFromJsonAsync<BotStatusResponse>("/api/bot/status"))!.Buying, Is.True);
        }
    }

    [Test]
    public async Task StartBuying_Live_VenueRejectsTheKey_Runs()
    {
        await Host.SetMarketKeyAsync();
        await Host.ConnectSteamAsync();
        StubTest(success: false, userToken: false);

        var response = await Client.PostAsync("/api/bot/buying/start", null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await Client.GetFromJsonAsync<BotStatusResponse>("/api/bot/status"))!.Buying, Is.True);
        }
    }

    [Test]
    public async Task StartSelling_Live_SteamNotConnected_Returns422()
    {
        await Host.SetMarketKeyAsync();
        StubTest();

        var response = await Client.PostAsync("/api/bot/selling/start", null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await response.ProblemDetailAsync(), Is.EqualTo("Connect your Steam account in Settings before starting."));
            Assert.That((await Client.JsonAsync("/api/bot/status")).GetProperty("selling").GetBoolean(), Is.False);
        }
    }

    // No venue stubs: nothing in the start path may reach a market, so the test would fail on an unmatched request if
    // preflight started asking one again.
    [Test]
    public async Task StartBuying_Live_SteamConnected_Runs()
    {
        await Host.SetMarketKeyAsync();
        await Host.ConnectSteamAsync();

        var response = await Client.PostAsync("/api/bot/buying/start", null);
        var status = await response.Content.ReadFromJsonAsync<BotStatusResponse>();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(status!.Buying, Is.True);
        Assert.That(status.DryRun, Is.False);
    }

    [Test]
    public async Task StopBuying_AfterStart_SetsNotBuying()
    {
        await SetDryRun(true);
        await Client.PostAsync("/api/bot/buying/start", null);

        var response = await Client.PostAsync("/api/bot/buying/stop", null);
        var status = await response.Content.ReadFromJsonAsync<BotStatusResponse>();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(status!.Buying, Is.False);
    }

    [Test]
    public async Task SetDryRun_Toggle_IsReflectedInStatus()
    {
        var on = await SetDryRun(true);
        Assert.That(on!.DryRun, Is.True);

        var off = await SetDryRun(false);
        Assert.That(off!.DryRun, Is.False);

        var status = await Client.GetFromJsonAsync<BotStatusResponse>("/api/bot/status");
        Assert.That(status!.DryRun, Is.False);
    }
}