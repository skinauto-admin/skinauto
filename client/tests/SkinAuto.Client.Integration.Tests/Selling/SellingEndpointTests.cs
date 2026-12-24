using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Selling;
using System.Net;
using System.Net.Http.Json;

namespace SkinAuto.Client.Integration.Tests.Selling;

public class SellingEndpointTests : IntegrationTest
{
    private const string Hash = "AWP | Asiimov (Field-Tested)";

    private static object AddPayload(string venueRef = "Cs2", string hash = Hash) => new
    {
        Operator = "tm",
        Ref = venueRef,
        MarketHashName = hash,
        Phase = (string?)null,
        Name = (string?)null,
        BasePrice = 50m,
        MinPrice = 40m,
        Capped = true,
        Undercut = false,
        PriceStep = 0.5m,
        Quantity = 1,
    };

    [Test]
    public async Task Add_ValidItem_PersistsAndReturnsView()
    {
        await Host.ConfirmCurrencyAsync();

        var response = await Client.PostAsJsonAsync("/api/selling", AddPayload());
        var item = await response.Content.ReadFromJsonAsync<SellItemResponse>();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(item!.Operator, Is.EqualTo("tm"));
        Assert.That(item.Group, Is.EqualTo("CS2"));
        Assert.That(item.MarketHashName, Is.EqualTo(Hash));
        Assert.That(item.MinPrice, Is.EqualTo(40m));

        var list = await Client.GetFromJsonAsync<IReadOnlyList<SellItemResponse>>("/api/selling");
        Assert.That(list, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Add_RefTheVenueDoesNotOwn_Returns422()
    {
        await Host.ConfirmCurrencyAsync();

        var response = await Client.PostAsJsonAsync("/api/selling", AddPayload(venueRef: "Halo"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await response.ProblemDetailAsync(), Is.EqualTo("That market doesn't have a section for this item."));
            Assert.That(await Client.CountAsync("/api/selling"), Is.Zero);
        }
    }

    [Test]
    public async Task Add_CurrencyNotConfirmed_Returns422()
    {
        var response = await Client.PostAsJsonAsync("/api/selling", AddPayload());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await response.ProblemDetailAsync(), Is.EqualTo("We could not read your market.com balance, so we don't know which currency this market prices in. Save your API key and switch the market on, then try again."));
            Assert.That(await Client.CountAsync("/api/selling"), Is.Zero);
        }
    }

    [Test]
    public async Task Add_DuplicateItem_Returns422()
    {
        await Host.ConfirmCurrencyAsync();
        await Client.PostAsJsonAsync("/api/selling", AddPayload());

        var response = await Client.PostAsJsonAsync("/api/selling", AddPayload());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await response.ProblemDetailAsync(), Is.EqualTo("You're already selling this item."));
            Assert.That(await Client.CountAsync("/api/selling"), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task Update_ExistingItem_ChangesFields()
    {
        await Host.ConfirmCurrencyAsync();
        var created = await (await Client.PostAsJsonAsync("/api/selling", AddPayload())).Content.ReadFromJsonAsync<SellItemResponse>();

        var response = await Client.PutAsJsonAsync($"/api/selling/{created!.Id}", new
        {
            Name = "Renamed",
            BasePrice = 60m,
            MinPrice = 55m,
            Capped = false,
            Undercut = true,
            PriceStep = 1m,
            Quantity = 2,
            Enabled = false,
        });
        var updated = await response.Content.ReadFromJsonAsync<SellItemResponse>();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(updated!.Name, Is.EqualTo("Renamed"));
        Assert.That(updated.MinPrice, Is.EqualTo(55m));
        Assert.That(updated.Quantity, Is.EqualTo(2));
        Assert.That(updated.Undercut, Is.True);
        Assert.That(updated.Enabled, Is.False);
    }

    [Test]
    public async Task Remove_ExistingItem_DeletesIt()
    {
        await Host.ConfirmCurrencyAsync();
        var created = await (await Client.PostAsJsonAsync("/api/selling", AddPayload())).Content.ReadFromJsonAsync<SellItemResponse>();

        var response = await Client.DeleteAsync($"/api/selling/{created!.Id}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        var list = await Client.GetFromJsonAsync<IReadOnlyList<SellItemResponse>>("/api/selling");
        Assert.That(list, Is.Empty);
    }

    [Test]
    public async Task Clear_RemovesEveryItem()
    {
        await Host.ConfirmCurrencyAsync();
        await Client.PostAsJsonAsync("/api/selling", AddPayload());
        await Client.PostAsJsonAsync("/api/selling", AddPayload(hash: "AK-47 | Redline (Field-Tested)"));

        var response = await Client.DeleteAsync("/api/selling");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        var list = await Client.GetFromJsonAsync<IReadOnlyList<SellItemResponse>>("/api/selling");
        Assert.That(list, Is.Empty);
    }
}