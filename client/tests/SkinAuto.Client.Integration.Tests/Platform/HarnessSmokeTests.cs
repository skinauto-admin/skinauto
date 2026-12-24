using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Infrastructure.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using System.Net;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Platform;

public class HarnessSmokeTests : IntegrationTest
{
    [Test]
    public async Task LoopbackApi_WithSecret_ServesRequest()
    {
        var response = await Client.GetAsync("/api/settings");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task LoopbackApi_WithoutSecret_IsUnauthorized()
    {
        using var anonymous = new HttpClient { BaseAddress = Client.BaseAddress };

        var response = await anonymous.GetAsync("/api/settings");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public void MarketHttpClient_BaseAddress_PointsAtWireMock()
    {
        var factory = Host.Services.GetRequiredService<IHttpClientFactory>();

        var market = factory.CreateClient(TmApiFactory.ClientName(Game.Cs2));

        Assert.That(market.BaseAddress, Is.EqualTo(new Uri(Host.Wire.Url!)));
    }
}