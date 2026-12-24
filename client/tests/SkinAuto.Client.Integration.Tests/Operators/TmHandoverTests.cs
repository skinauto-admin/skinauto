using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Operators;

// Reading the venue's p2p delivery template. Every field here is load-bearing: the token addresses the buyer, the message
// is how the venue credits the sale, and a template missing either must hold the sale rather than half-send it.
public class TmHandoverTests : IntegrationTest
{
    private void StubGiveP2pAll(object body) =>
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/trade-request-give-p2p-all").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(body)));

    private static object Offer(ulong partner = 163191061UL, string? token = "tok3n", string? message = "hash 1/a", object? items = null) =>
        new
        {
            partner,
            token,
            tradeoffermessage = message,
            items = items ?? new[] { new { appid = 730, contextid = 2, assetid = "987654321", amount = 1 } },
        };

    private async Task<IReadOnlyList<PendingHandover>> HandoversAsync()
    {
        await Host.SetMarketKeyAsync();
        using var scope = Host.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ITmClient>().GetPendingHandoversAsync(Game.Cs2);
    }

    [Test]
    public async Task PendingHandover_IsReadAsASendableDraft()
    {
        StubGiveP2pAll(new { success = true, offers = new[] { Offer() } });

        var handovers = await HandoversAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(handovers, Has.Count.EqualTo(1));
            Assert.That(handovers[0].Draft.Partner.SteamId64, Is.EqualTo(76561198123456789UL));
            Assert.That(handovers[0].Draft.AccessToken, Is.EqualTo("tok3n"));
            Assert.That(handovers[0].Draft.Message, Is.EqualTo("hash 1/a"));
            Assert.That(handovers[0].Draft.Items.Single().AssetId, Is.EqualTo(987654321L));
        }
    }

    // The venue reports the 32-bit account id, and the draft has to carry the 64-bit steamid Steam's form wants.
    [Test]
    public async Task A32BitPartner_IsWidenedToASteamId()
    {
        StubGiveP2pAll(new { success = true, offers = new[] { Offer(partner: 163191061UL) } });

        Assert.That((await HandoversAsync())[0].Draft.Partner.AccountId, Is.EqualTo(163191061U));
    }

    // Idle is the resting state, exactly as it is for /api/v2/trades: nothing to deliver answers success=false.
    [Test]
    public async Task NothingToDeliver_IsEmptyRatherThanAFailure()
    {
        StubGiveP2pAll(new { success = false, error = "not active offers" });

        Assert.That(await HandoversAsync(), Is.Empty);
    }

    [Test]
    public async Task TemplateWithoutAToken_IsSkipped()
    {
        StubGiveP2pAll(new { success = true, offers = new[] { Offer(token: null) } });

        Assert.That(await HandoversAsync(), Is.Empty);
    }

    // Without the tracking message the buyer gets the item and the venue never credits the seller - worse than not sending.
    [Test]
    public async Task TemplateWithoutTheTrackingMessage_IsSkipped()
    {
        StubGiveP2pAll(new { success = true, offers = new[] { Offer(message: null) } });

        Assert.That(await HandoversAsync(), Is.Empty);
    }

    [Test]
    public async Task TemplateWithNoItems_IsSkipped()
    {
        StubGiveP2pAll(new { success = true, offers = new[] { Offer(items: Array.Empty<object>()) } });

        Assert.That(await HandoversAsync(), Is.Empty);
    }

    [Test]
    public async Task TemplateWithAnUnparseableAssetId_IsSkipped()
    {
        StubGiveP2pAll(new
        {
            success = true,
            offers = new[] { Offer(items: new[] { new { appid = 730, contextid = 2, assetid = "not-a-number", amount = 1 } }) },
        });

        Assert.That(await HandoversAsync(), Is.Empty);
    }

    // The venue groups several of one buyer's purchases into a single template. Sending only the readable ones would let
    // the ack report a completed handover while the buyer is still short an item, and nothing would be left saying so.
    [Test]
    public async Task TemplateWhereOnlyOneAssetIdIsUnparseable_IsHeldWholeRatherThanSentShort()
    {
        StubGiveP2pAll(new
        {
            success = true,
            offers = new[]
            {
                Offer(items: new[]
                {
                    new { appid = 730, contextid = 2, assetid = "987654321", amount = 1 },
                    new { appid = 730, contextid = 2, assetid = "not-a-number", amount = 1 },
                }),
            },
        });

        Assert.That(await HandoversAsync(), Is.Empty);
    }

    // A quantity the venue leaves at zero would send an empty asset entry, so it is floored at one.
    [Test]
    public async Task MissingAmount_DefaultsToOne()
    {
        StubGiveP2pAll(new
        {
            success = true,
            offers = new[] { Offer(items: new[] { new { appid = 730, contextid = 2, assetid = "5", amount = 0 } }) },
        });

        Assert.That((await HandoversAsync())[0].Draft.Items.Single().Amount, Is.EqualTo(1));
    }

    [Test]
    public async Task EveryPendingSale_IsReturned()
    {
        StubGiveP2pAll(new { success = true, offers = new[] { Offer(), Offer(partner: 163191062UL), Offer(partner: 163191063UL) } });

        Assert.That(await HandoversAsync(), Has.Count.EqualTo(3));
    }

    [Test]
    public async Task AckHandover_TellsTheVenueTheOfferId()
    {
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/trade-ready").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":true}"""));

        await Host.SetMarketKeyAsync();
        using var scope = Host.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ITmClient>().AckHandoverAsync(Game.Cs2, new TradeOfferId("88123"));

        Assert.That(
            Host.Wire.FindLogEntries(Request.Create().WithPath("/api/v2/trade-ready").WithParam("tradeoffer", "88123").UsingGet()),
            Is.Not.Empty);
    }

    // A venue the user never configured must not warn on every delivery cycle.
    [Test]
    public async Task WithoutAMarketKey_IsEmptyRatherThanThrowing()
    {
        StubGiveP2pAll(new { success = true, offers = new[] { Offer() } });

        using var scope = Host.CreateScope();
        var handovers = await scope.ServiceProvider.GetRequiredService<ITmClient>().GetPendingHandoversAsync(Game.Cs2);

        Assert.That(handovers, Is.Empty);
    }

    // The item is already promised once Steam accepted the send, so a refused ack is logged and swallowed, never thrown.
    [Test]
    public async Task AckHandover_WhenTheVenueRefuses_DoesNotThrow()
    {
        Host.Wire
            .Given(Request.Create().WithPath("/api/v2/trade-ready").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""{"success":false,"error":"unknown tradeoffer"}"""));

        await Host.SetMarketKeyAsync();
        using var scope = Host.CreateScope();
        var client = scope.ServiceProvider.GetRequiredService<ITmClient>();

        await Assert.ThatAsync(async () => await client.AckHandoverAsync(Game.Cs2, new TradeOfferId("88123")), Throws.Nothing);
    }
}