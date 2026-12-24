using SkinAuto.Client.Integration.Tests.Harness;
using System.Net;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Buying;

public class MarketQueryEndpointTests : IntegrationTest
{
    private const string Hash = "AWP | Asiimov (Field-Tested)";

    private void Stub(string path, string json) =>
        Host.Wire
            .Given(Request.Create().WithPath(path).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithHeader("Content-Type", "application/json").WithBody(json));

    [Test]
    public async Task GetItemInfo_ReturnsPriceHistory()
    {
        await Host.SetMarketKeyAsync();
        Stub("/api/v2/get-list-items-info",
            "{\"success\":true,\"data\":{\"" + Hash + "\":{\"min\":40.0,\"max\":60.0,\"average\":50.0,\"history\":[[1700000000,45.5]]}}}");

        var json = await Client.GetStringAsync($"/api/buying/item-info?operator=tm&ref=Cs2&hashName={Uri.EscapeDataString(Hash)}");

        Assert.That(json, Does.Contain("45.5"));
    }

    [Test]
    public async Task GetItemInfo_MissingItem_ReturnsNoContent()
    {
        await Host.SetMarketKeyAsync();
        Stub("/api/v2/get-list-items-info", """{"success":true,"data":{}}""");

        var response = await Client.GetAsync("/api/buying/item-info?operator=tm&ref=Cs2&hashName=absent");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
    }
}