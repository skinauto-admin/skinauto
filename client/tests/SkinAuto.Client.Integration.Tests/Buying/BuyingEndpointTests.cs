using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Buying;
using System.Net;
using System.Net.Http.Json;

namespace SkinAuto.Client.Integration.Tests.Buying;

public class BuyingEndpointTests : IntegrationTest
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";
    private const string Link = "https://market.csgo.com/en/Rifle/AK-47/AK-47%20%7C%20Redline%20(Field-Tested)";

    private static object AddPayload(decimal basePrice = 10m, decimal maxPrice = 12m, string link = Link) => new
    {
        Link = link,
        Name = (string?)null,
        BasePrice = basePrice,
        MaxPrice = maxPrice,
        Capped = true,
        Undercut = false,
        PriceStep = 0.1m,
        Quantity = 1,
        SnipeEnabled = false,
        SnipePrice = (decimal?)null,
    };

    private async Task ReadyToBuyAsync()
    {
        await Host.SeedNameAsync(Game.Cs2, Hash);
        await Host.ConfirmCurrencyAsync();
    }

    [Test]
    public async Task Add_ValidItem_PersistsAndReturnsView()
    {
        await ReadyToBuyAsync();

        var response = await Client.PostAsJsonAsync("/api/buying", AddPayload());
        var item = await response.Content.ReadFromJsonAsync<BuyItemResponse>();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(item!.Operator, Is.EqualTo("tm"));
        Assert.That(item.Group, Is.EqualTo("CS2"));
        Assert.That(item.ImageUrl, Does.StartWith("https://cdn2.csgo.com/"));
        Assert.That(item.MarketUrl, Does.StartWith("https://market.csgo.com/en/"));
        Assert.That(item.MarketHashName, Is.EqualTo(Hash));
        Assert.That(item.Name, Is.EqualTo(Hash));

        var list = await Client.GetFromJsonAsync<IReadOnlyList<BuyItemResponse>>("/api/buying");
        Assert.That(list, Has.Count.EqualTo(1));
    }

    // The link decides the venue, so a host no operator claims is rejected before any catalogue is consulted.
    [Test]
    public async Task Add_LinkFromAnUnsupportedHost_Returns422()
    {
        await Host.ConfirmCurrencyAsync();

        var response = await Client.PostAsJsonAsync("/api/buying", AddPayload(link: "https://skinport.com/item/ak-47-redline-field-tested"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await response.ProblemDetailAsync(), Is.EqualTo("No supported market recognises that link."));
            Assert.That(await Client.CountAsync("/api/buying"), Is.Zero);
        }
    }

    [Test]
    public async Task Add_InvalidLink_Returns422()
    {
        await ReadyToBuyAsync();

        var response = await Client.PostAsJsonAsync("/api/buying", new
        {
            Link = "not-a-url",
            BasePrice = 10m,
            MaxPrice = 12m,
            Capped = true,
            Undercut = false,
            PriceStep = 0.1m,
            Quantity = 1,
            SnipeEnabled = false,
            SnipePrice = (decimal?)null,
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await response.ProblemDetailAsync(), Is.EqualTo("Enter a full market item link (https://…)."));
            Assert.That(await Client.CountAsync("/api/buying"), Is.Zero);
        }
    }

    [Test]
    public async Task Add_CurrencyNotConfirmed_Returns422()
    {
        await Host.SeedNameAsync(Game.Cs2, Hash);

        var response = await Client.PostAsJsonAsync("/api/buying", AddPayload());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await response.ProblemDetailAsync(), Is.EqualTo("We could not read your market.com balance, so we don't know which currency this market prices in. Save your API key and switch the market on, then try again."));
            Assert.That(await Client.CountAsync("/api/buying"), Is.Zero);
        }
    }

    [Test]
    public async Task Update_ExistingItem_ChangesPrices()
    {
        await ReadyToBuyAsync();
        var created = await (await Client.PostAsJsonAsync("/api/buying", AddPayload())).Content.ReadFromJsonAsync<BuyItemResponse>();

        var update = new
        {
            Name = "Renamed",
            BasePrice = 20m,
            MaxPrice = 25m,
            Capped = true,
            Undercut = true,
            PriceStep = 0.5m,
            Quantity = 3,
            SnipeEnabled = false,
            SnipePrice = (decimal?)null,
            Enabled = false,
        };
        var response = await Client.PutAsJsonAsync($"/api/buying/{created!.Id}", update);
        var updated = await response.Content.ReadFromJsonAsync<BuyItemResponse>();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(updated!.Name, Is.EqualTo("Renamed"));
        Assert.That(updated.BasePrice, Is.EqualTo(20m));
        Assert.That(updated.MaxPrice, Is.EqualTo(25m));
        Assert.That(updated.Quantity, Is.EqualTo(3));
        Assert.That(updated.Enabled, Is.False);
    }

    [Test]
    public async Task Remove_ExistingItem_DeletesIt()
    {
        await ReadyToBuyAsync();
        var created = await (await Client.PostAsJsonAsync("/api/buying", AddPayload())).Content.ReadFromJsonAsync<BuyItemResponse>();

        var response = await Client.DeleteAsync($"/api/buying/{created!.Id}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        var list = await Client.GetFromJsonAsync<IReadOnlyList<BuyItemResponse>>("/api/buying");
        Assert.That(list, Is.Empty);
    }

    [Test]
    public async Task Clear_RemovesEveryItem()
    {
        await ReadyToBuyAsync();
        await Host.SeedNameAsync(Game.Cs2, "AWP | Asiimov (Field-Tested)", nameId: 2);
        await Client.PostAsJsonAsync("/api/buying", AddPayload());
        await Client.PostAsJsonAsync("/api/buying", new
        {
            Link = "https://market.csgo.com/en/Rifle/AWP/AWP%20%7C%20Asiimov%20(Field-Tested)",
            BasePrice = 30m,
            MaxPrice = 35m,
            Capped = true,
            Undercut = false,
            PriceStep = 0.1m,
            Quantity = 1,
            SnipeEnabled = false,
            SnipePrice = (decimal?)null,
        });

        var response = await Client.DeleteAsync("/api/buying");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        var list = await Client.GetFromJsonAsync<IReadOnlyList<BuyItemResponse>>("/api/buying");
        Assert.That(list, Is.Empty);
    }
}