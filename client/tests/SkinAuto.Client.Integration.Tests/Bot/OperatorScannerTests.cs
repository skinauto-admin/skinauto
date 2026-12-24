using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Bot.GetPurchases;
using System.Net.Http.Json;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Bot;

public sealed class OperatorScannerTests : IntegrationTest
{
    private const string Cheap = "AK-47 | Redline (Field-Tested)";
    private const string Broken = "AWP | Asiimov (Field-Tested)";

    private static IRequestBuilder Search => Request.Create().WithPath("/api/v2/search-item-by-hash-name").UsingGet();

    private static IRequestBuilder Buy => Request.Create().WithPath("/api/v2/buy").UsingGet();

    [Test]
    public async Task Scan_BuysASnipeItemListedUnderItsSnipePrice()
    {
        await ReadyAsync();
        await AddSnipeAsync(Cheap, nameId: 1);
        StubSearch(Cheap, units: 5000);
        StubBuy();

        await ScanAsync();

        var purchases = await Client.GetFromJsonAsync<IReadOnlyList<PurchaseLogResponse>>("/api/bot/purchases");
        Assert.That(purchases!.Single().Status, Is.EqualTo(PurchaseStatus.Purchased));
    }

    [Test]
    public async Task Scan_WhileNotBuying_QuotesNothing()
    {
        await ReadyAsync();
        await AddSnipeAsync(Cheap, nameId: 1);
        Host.SetBotBuying(false);

        await ScanAsync();

        Assert.That(Host.Wire.FindLogEntries(Search), Is.Empty);
    }

    [Test]
    public async Task Scan_SkipsItemsWithSnipeOff()
    {
        await ReadyAsync();
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Cheap);

        await ScanAsync();

        Assert.That(Host.Wire.FindLogEntries(Search), Is.Empty);
    }

    [Test]
    public async Task Scan_SkipsAVenueSwitchedOff()
    {
        await ReadyAsync();
        await AddSnipeAsync(Cheap, nameId: 1);
        using (var scope = Host.CreateScope())
        {
            var configs = scope.ServiceProvider.GetRequiredService<OperatorConfigs>();
            var config = await configs.ForAsync(scope.ServiceProvider.GetRequiredService<IOperatorRegistry>().Get(OperatorId.Tm));
            config.Disable();
            await configs.SaveAsync(config);
        }

        await ScanAsync();

        Assert.That(Host.Wire.FindLogEntries(Search), Is.Empty);
    }

    [Test]
    public async Task Scan_OneItemFailing_DoesNotStopTheOthers()
    {
        await ReadyAsync();
        await AddSnipeAsync(Broken, nameId: 2);
        await AddSnipeAsync(Cheap, nameId: 1);
        Host.Wire.Given(Search.WithParam("hash_name", Broken)).AtPriority(1).RespondWith(Response.Create().WithStatusCode(400));
        StubSearch(Cheap, units: 5000);
        StubBuy();

        await ScanAsync();

        Assert.That(Host.Wire.FindLogEntries(Buy.WithParam("hash_name", Cheap)), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Scan_RightAfterAFailedQuote_DoesNotRetryTheItemBeforeItsInterval()
    {
        await ReadyAsync();
        await AddSnipeAsync(Broken, nameId: 2);
        Host.Wire.Given(Search).RespondWith(Response.Create().WithStatusCode(400));

        await ScanAsync();
        await ScanAsync();

        Assert.That(Host.Wire.FindLogEntries(Search), Has.Count.EqualTo(1));
    }

    private async Task ReadyAsync()
    {
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        Host.SetBotBuying(true);
    }

    private async Task AddSnipeAsync(string hash, long nameId)
    {
        await Host.SeedNameAsync(Game.Cs2, hash, nameId);
        var created = await Client.PostAsJsonAsync("/api/buying", new
        {
            Link = $"https://market.csgo.com/en/Rifle/x/{Uri.EscapeDataString(hash)}",
            Name = (string?)null,
            BasePrice = 10m,
            MaxPrice = 100m,
            Capped = true,
            Undercut = false,
            PriceStep = 0.1m,
            Quantity = 1,
            SnipeEnabled = true,
            SnipePrice = (decimal?)10m,
        });
        created.EnsureSuccessStatusCode();
    }

    private void StubSearch(string hash, int units) =>
        Host.Wire.Given(Search.WithParam("hash_name", hash)).AtPriority(5).RespondWith(Response.Create()
            .WithStatusCode(200).WithHeader("Content-Type", "application/json")
            .WithBody(JsonSerializer.Serialize(new { success = true, data = new[] { new { id = "1", price = units, count = 1 } } })));

    private void StubBuy() =>
        Host.Wire.Given(Buy).RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json")
            .WithBody("""{"success":true,"id":"11868676085"}"""));

    private async Task ScanAsync()
    {
        using var scope = Host.CreateScope();
        await scope.ServiceProvider.GetRequiredService<OperatorScanner>().ScanAsync();
    }
}