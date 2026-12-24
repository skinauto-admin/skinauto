using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.Features.Lists;
using SkinAuto.Client.Shell.Features.Profiles;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;

namespace SkinAuto.Client.Integration.Tests.Lists;

public class ListExportImportTests : IntegrationTest
{
    private const string Redline = "AK-47 | Redline (Field-Tested)";
    private const string Asiimov = "AWP | Asiimov (Field-Tested)";

    [Test]
    public async Task Buying_ExportedThenImported_ComesBackTheSame()
    {
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Redline, quantity: 3);
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Asiimov, basePrice: 30m, maxPrice: 35m);
        var exported = await ExportAsync("buying");
        await Client.DeleteAsync("/api/buying");

        var response = await ImportAsync("buying", exported);
        var imported = await response.Content.ReadFromJsonAsync<ImportListResponse>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(imported!.Count, Is.EqualTo(2));
            Assert.That(JsonNode.DeepEquals((await ExportAsync("buying"))["items"], exported["items"]), Is.True);
        }
    }

    [Test]
    public async Task Selling_ExportedThenImported_ComesBackTheSame()
    {
        await Host.AddSellItemViaDbAsync(Game.Cs2, Asiimov, quantity: 2);
        var exported = await ExportAsync("selling");
        await Client.DeleteAsync("/api/selling");

        var response = await ImportAsync("selling", exported);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(JsonNode.DeepEquals((await ExportAsync("selling"))["items"], exported["items"]), Is.True);
        }
    }

    [Test]
    public async Task Import_ReplacesTheWholeList()
    {
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Asiimov);
        var file = await ExportAsync("buying");
        await Client.DeleteAsync("/api/buying");
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Redline);

        await ImportAsync("buying", file);

        Assert.That(Names(await ExportAsync("buying")), Is.EqualTo([Asiimov]));
    }

    // Owner decision: an item switched off when it was exported stays off, and one switched on starts trading.
    [Test]
    public async Task Import_KeepsEachItemsOnOffState()
    {
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Redline);
        var file = await ExportAsync("buying");
        file["items"]![0]!["enabled"] = false;

        await ImportAsync("buying", file);

        Assert.That((bool)(await ExportAsync("buying"))["items"]![0]!["enabled"]!, Is.False);
    }

    [Test]
    public async Task ASellingFile_IsRefusedOnBuying_AndTheListIsUntouched()
    {
        await Host.AddSellItemViaDbAsync(Game.Cs2, Asiimov);
        var sellingFile = await ExportAsync("selling");
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Redline);

        var response = await ImportAsync("buying", sellingFile);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await response.ProblemDetailAsync(), Is.EqualTo("This is a selling list - import it on the selling page."));
            Assert.That(Names(await ExportAsync("buying")), Is.EqualTo([Redline]));
        }
    }

    [Test]
    public async Task OneBadItem_RefusesTheWholeFile_NamingIt()
    {
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Redline);
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Asiimov);
        var file = await ExportAsync("buying");
        await Client.DeleteAsync("/api/buying");
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Redline);
        file["items"]![1]!["basePrice"] = 0;

        var response = await ImportAsync("buying", file);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await response.ProblemDetailAsync(), Does.StartWith($"Item 2 ({Asiimov}):"));
            Assert.That(Names(await ExportAsync("buying")), Is.EqualTo([Redline]));
        }
    }

    // The bot only counts a fill after the item's activation time, so a fill that landed just before the import must still
    // count against the item it comes back as - which it does only if the time comes back too.
    [Test]
    public async Task Import_KeepsEachItemsActivationTime()
    {
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Redline);
        await Host.AddSellItemViaDbAsync(Game.Cs2, Asiimov);
        var buying = await ExportAsync("buying");
        var selling = await ExportAsync("selling");
        await Client.DeleteAsync("/api/buying");
        await Client.DeleteAsync("/api/selling");

        await ImportAsync("buying", buying);
        await ImportAsync("selling", selling);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((string?)(await ExportAsync("buying"))["items"]![0]!["activeSince"], Is.EqualTo((string?)buying["items"]![0]!["activeSince"]));
            Assert.That((string?)(await ExportAsync("selling"))["items"]![0]!["listedSince"], Is.EqualTo((string?)selling["items"]![0]!["listedSince"]));
        }
    }

    [Test]
    public async Task TheSameSellItemTwice_IsRefused_NamingTheSecond()
    {
        await Host.AddSellItemViaDbAsync(Game.Cs2, Asiimov);
        var file = await ExportAsync("selling");
        file["items"]!.AsArray().Add(file["items"]![0]!.DeepClone());

        var response = await ImportAsync("selling", file);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await response.ProblemDetailAsync(), Is.EqualTo($"Item 2 ({Asiimov}): it's already earlier in the file."));
        }
    }

    [Test]
    public async Task AnItemForASectionTheMarketDoesNotHave_IsRefused()
    {
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Redline);
        var file = await ExportAsync("buying");
        file["items"]![0]!["operatorRef"] = "NotAGame";

        var response = await ImportAsync("buying", file);

        Assert.That(await response.ProblemDetailAsync(), Is.EqualTo($"Item 1 ({Redline}): that market doesn't have a section for this item."));
    }

    [Test]
    public async Task ANullItem_IsRefusedAsNotAListFile()
    {
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Redline);
        var file = await ExportAsync("buying");
        file["items"]!.AsArray().Add(null);

        var response = await ImportAsync("buying", file);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await response.ProblemDetailAsync(), Is.EqualTo("This isn't a SkinAuto list file."));
        }
    }

    [Test]
    public async Task AFileThatIsNotAList_IsRefused()
    {
        var response = await Client.PostAsync("/api/buying/import", new StringContent("{\"hello\":1}", Encoding.UTF8, "application/json"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(await response.ProblemDetailAsync(), Is.EqualTo("This isn't a SkinAuto list file."));
        }
    }

    [Test]
    public async Task AFileFromANewerVersion_IsRefused()
    {
        var file = await ExportAsync("buying");
        file["version"] = 99;

        var response = await ImportAsync("buying", file);

        Assert.That(await response.ProblemDetailAsync(), Does.Contain("newer version of SkinAuto"));
    }

    [Test]
    public async Task Import_ReplacesOnlyTheViewedProfilesList()
    {
        await Host.AddBuyItemViaDbAsync(Game.Cs2, Redline);
        var file = await ExportAsync("buying");
        var second = await (await Client.PostAsJsonAsync("/api/profiles", new { Name = "Second" })).Content.ReadFromJsonAsync<ProfileResponse>();
        await Client.PostAsync($"/api/profiles/{second!.Id}/view", null);
        file["items"]![0]!["marketHashName"] = Asiimov;
        file["items"]![0]!["name"] = Asiimov;

        await ImportAsync("buying", file);
        var onSecond = Names(await ExportAsync("buying"));
        var first = (await Client.GetFromJsonAsync<IReadOnlyList<ProfileResponse>>("/api/profiles"))!.Single(p => p.Id != second.Id);
        await Client.PostAsync($"/api/profiles/{first.Id}/view", null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(onSecond, Is.EqualTo([Asiimov]));
            Assert.That(Names(await ExportAsync("buying")), Is.EqualTo([Redline]));
        }
    }

    private async Task<JsonObject> ExportAsync(string list) =>
        JsonNode.Parse(await Client.GetByteArrayAsync($"/api/{list}/export"))!.AsObject();

    private Task<HttpResponseMessage> ImportAsync(string list, JsonNode file) =>
        Client.PostAsync($"/api/{list}/import", new StringContent(file.ToJsonString(), Encoding.UTF8, "application/json"));

    private static string[] Names(JsonObject file) =>
        [.. file["items"]!.AsArray().Select(item => (string)item!["marketHashName"]!)];
}