using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Bot.GetPurchases;
using System.Net.Http.Json;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Bot;

public class BuyCoordinatorTests : IntegrationTest
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";
    private const string Link = "https://market.csgo.com/en/Rifle/AK-47/AK-47%20%7C%20Redline%20(Field-Tested)";

    private async Task AddSnipeReadyItemAsync()
    {
        await Host.SeedNameAsync(Game.Cs2, Hash);
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        var created = await Client.PostAsJsonAsync("/api/buying", new
        {
            Link,
            Name = (string?)null,
            BasePrice = 10m,
            MaxPrice = 100m,
            Capped = true,
            Undercut = false,
            PriceStep = 0.1m,
            Quantity = 1,
            SnipeEnabled = true,
            SnipePrice = (decimal?)100m,
        });
        created.EnsureSuccessStatusCode();
        Host.SetBotRunning(true);
    }

    private void StubBuy(bool success, TimeSpan? delay = null)
    {
        var response = Response.Create()
            .WithStatusCode(200)
            .WithHeader("Content-Type", "application/json")
            .WithBody(JsonSerializer.Serialize(new { success, id = success ? "11868676085" : (string?)null, error = success ? null : "no offers" }));
        Host.Wire.Given(BuyRequest).RespondWith(delay is { } wait ? response.WithDelay(wait) : response);
    }

    private Task<IReadOnlyList<PurchaseLogResponse>?> Purchases() =>
        Client.GetFromJsonAsync<IReadOnlyList<PurchaseLogResponse>>("/api/bot/purchases");

    [Test]
    public async Task Evaluate_LiveSnipe_Success_LogsPurchased()
    {
        await AddSnipeReadyItemAsync();
        StubBuy(success: true);

        await Host.EvaluateFirstBuyAsync(knownPrice: 50m);

        var purchases = await Purchases();
        Assert.That(purchases!.Any(p => p.Status == PurchaseStatus.Purchased && p.MarketHashName == Hash), Is.True);
    }

    [Test]
    public async Task Evaluate_LiveSnipe_Rejected_LogsFailed()
    {
        await AddSnipeReadyItemAsync();
        StubBuy(success: false);

        await Host.EvaluateFirstBuyAsync(knownPrice: 50m);

        var purchases = await Purchases();
        Assert.That(purchases!.Any(p => p.Status == PurchaseStatus.Failed), Is.True);
    }

    [Test]
    public async Task Evaluate_InDryRun_LogsDryRun_AndDoesNotCallMarket()
    {
        await AddSnipeReadyItemAsync();
        await Host.SetVerboseActivityAsync(true);
        await Client.PostAsJsonAsync("/api/bot/dry-run", new { Enabled = true });
        StubBuy(success: true);

        await Host.EvaluateFirstBuyAsync(knownPrice: 50m);

        var purchases = await Purchases();
        Assert.That(purchases!.Any(p => p.Status == PurchaseStatus.DryRun), Is.True);
        Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/buy").UsingGet()), Is.Empty);
    }

    [Test]
    public async Task Evaluate_PriceAboveSnipe_DoesNotBuy()
    {
        await AddSnipeReadyItemAsync();
        StubBuy(success: true);

        await Host.EvaluateFirstBuyAsync(knownPrice: 150m);

        var purchases = await Purchases();
        Assert.That(purchases!, Is.Empty);
        Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/buy").UsingGet()), Is.Empty);
    }

    [Test]
    public async Task Reconcile_PendingPurchase_RecordsStage()
    {
        await AddSnipeReadyItemAsync();
        StubBuy(success: true);
        await Host.EvaluateFirstBuyAsync(knownPrice: 50m);

        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/get-buy-info-by-custom-id").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":true,"data":{"stage":"2","paid":50.0,"market_hash_name":"AK-47 | Redline (Field-Tested)"}}"""));

        await Host.ReconcilePurchasesAsync();

        var purchases = await Purchases();
        Assert.That(purchases!.Single(p => p.Status == PurchaseStatus.Purchased).Stage, Is.EqualTo("2"));
    }

    // A fill carries no custom id of ours; asked by its "order-<id>" label, buy-info answered "not found" every tick for a
    // day and the stage was never recorded (live, 2026-10-04). It is read from history by the venue's item id instead.
    [Test]
    public async Task Reconcile_OrderFill_RecordsItsStageFromHistory_NotBuyInfo()
    {
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.AddPurchaseLogAsync(PurchaseLog.CreateFill(
            new ItemKey(OperatorId.Tm, Hash, "Cs2"), 0.024m, Currency.Usd, 11883820654L, DateTimeOffset.UtcNow.AddMinutes(-2)));
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/history").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":true,"data":[{"item_id":"11883820654","event":"buy","stage":"5","causer":"buyer","paid":"24","assetid":"53928430251"}]}"""));

        await Host.ReconcilePurchasesAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await Purchases())!.Single().Stage, Is.EqualTo("5"));
            Assert.That(Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/get-buy-info-by-custom-id").UsingGet()), Is.Empty);
        }
    }

    [Test]
    public async Task Evaluate_TwoListingsAtOnceForTheLastCopy_BuysOnce()
    {
        await AddSnipeReadyItemAsync();
        StubBuy(success: true, delay: TimeSpan.FromMilliseconds(300));

        await Task.WhenAll(Host.EvaluateFirstBuyAsync(knownPrice: 50m), Host.EvaluateFirstBuyAsync(knownPrice: 50m));

        var purchases = await Purchases();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Host.Wire.FindLogEntries(BuyRequest), Has.Count.EqualTo(1));
            Assert.That(purchases!.Count(p => p.Status == PurchaseStatus.Purchased), Is.EqualTo(1));
            Assert.That((await Host.GetBuyItemAsync(Hash))!.Quantity, Is.Zero);
        }
    }

    [Test]
    public async Task Evaluate_Rejected_KeepsTheQuantity_SoTheNextListingCanBuy()
    {
        await AddSnipeReadyItemAsync();
        StubBuy(success: false);

        await Host.EvaluateFirstBuyAsync(knownPrice: 50m);

        Assert.That((await Host.GetBuyItemAsync(Hash))!.Quantity, Is.EqualTo(1));
    }

    [Test]
    public async Task Evaluate_BuyRequestFailsInFlight_LogsUnconfirmed_AndDoesNotBuyAgain()
    {
        await AddSnipeReadyItemAsync();
        Host.Wire.Given(BuyRequest).RespondWith(Response.Create().WithStatusCode(502));

        await Host.EvaluateFirstBuyAsync(knownPrice: 50m);
        await Host.EvaluateFirstBuyAsync(knownPrice: 50m);

        var purchases = await Purchases();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(purchases!.Select(p => p.Status), Is.EqualTo([PurchaseStatus.Unconfirmed]));
            Assert.That(Host.Wire.FindLogEntries(BuyRequest), Has.Count.EqualTo(1));
            Assert.That((await Host.GetBuyItemAsync(Hash))!.Quantity, Is.Zero);
        }
    }

    [Test]
    public async Task Evaluate_CancelledWhileTheBuyIsInFlight_LogsUnconfirmed_AndRethrows()
    {
        await AddSnipeReadyItemAsync();
        StubBuy(success: true, delay: TimeSpan.FromSeconds(5));
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await Assert.ThatAsync(async () => await Host.EvaluateFirstBuyAsync(knownPrice: 50m, stop.Token), Throws.InstanceOf<OperationCanceledException>());

        var purchases = await Purchases();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(purchases!.Select(p => p.Status), Is.EqualTo([PurchaseStatus.Unconfirmed]));
            Assert.That((await Host.GetBuyItemAsync(Hash))!.Quantity, Is.Zero);
        }
    }

    [Test]
    public async Task Reconcile_UnconfirmedBuyTheVenueKnows_BecomesPurchased()
    {
        await AddSnipeReadyItemAsync();
        await SeedUnconfirmedAsync(age: TimeSpan.FromMinutes(1));
        StubBuyInfo("""{"success":true,"data":{"stage":"1","paid":50.0}}""");

        await Host.ReconcilePurchasesAsync();

        var row = (await Purchases())!.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Status, Is.EqualTo(PurchaseStatus.Purchased));
            Assert.That(row.Stage, Is.EqualTo("1"));
        }
    }

    [Test]
    public async Task Reconcile_UnconfirmedBuyTheVenueNeverSaw_FailsAndGivesTheQuantityBack()
    {
        await AddSnipeReadyItemAsync();
        await SeedUnconfirmedAsync(age: TimeSpan.FromMinutes(10));
        StubBuyInfo("""{"success":false,"error":"not found"}""");

        await Host.ReconcilePurchasesAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await Purchases())!.Single().Status, Is.EqualTo(PurchaseStatus.Failed));
            Assert.That((await Host.GetBuyItemAsync(Hash))!.Quantity, Is.EqualTo(2));
        }
    }

    [Test]
    public async Task Reconcile_RecentUnconfirmedBuyTheVenueDoesNotKnowYet_StaysUnconfirmed()
    {
        await AddSnipeReadyItemAsync();
        await SeedUnconfirmedAsync(age: TimeSpan.FromSeconds(30));
        StubBuyInfo("""{"success":false,"error":"not found"}""");

        await Host.ReconcilePurchasesAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await Purchases())!.Single().Status, Is.EqualTo(PurchaseStatus.Unconfirmed));
            Assert.That((await Host.GetBuyItemAsync(Hash))!.Quantity, Is.EqualTo(1));
        }
    }

    private static IRequestBuilder BuyRequest => Request.Create().WithPath("/api/v2/buy").UsingGet();

    private Task SeedUnconfirmedAsync(TimeSpan age) =>
        Host.AddPurchaseLogAsync(PurchaseLog.Create(
            ItemKey.For(OperatorId.Tm, new ItemRef(Hash, null, Game.Cs2.ToString())),
            50m, Currency.Usd, "unconfirmed-ref", PurchaseStatus.Unconfirmed, DateTimeOffset.UtcNow - age));

    private void StubBuyInfo(string body) =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/get-buy-info-by-custom-id").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody(body));
}