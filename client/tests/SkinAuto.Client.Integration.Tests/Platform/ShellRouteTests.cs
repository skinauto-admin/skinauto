using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Integration.Tests.Harness;
using SkinAuto.Client.Shell.ExceptionHandlers;
using System.Net;
using System.Net.Http.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace SkinAuto.Client.Integration.Tests.Platform;

public sealed class ShellRouteTests : IntegrationTest
{
    [Test]
    public async Task OpenExternal_AMarketLink_OpensItInTheBrowser()
    {
        const string Link = "https://market.csgo.com/en/Rifle/AK-47/AK-47%20%7C%20Redline%20(Field-Tested)";

        var response = await Client.PostAsJsonAsync("/api/open-external", new { Url = Link });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(Host.Browser.Opened.Select(u => new Uri(u)), Is.EqualTo([new Uri(Link)]));
        }
    }

    [TestCase("https://evil.example/phish")]
    [TestCase("http://market.csgo.com/en/item")]
    [TestCase("javascript:alert(1)")]
    public async Task OpenExternal_AnythingElse_IsRefused_AndOpensNothing(string url)
    {
        var response = await Client.PostAsJsonAsync("/api/open-external", new { Url = url });

        using (Assert.EnterMultipleScope())
        {
            Assert.That((int)response.StatusCode, Is.InRange(400, 499));
            Assert.That(Host.Browser.Opened, Is.Empty);
        }
    }
    [Test]
    public async Task BuyMarket_WhenTheMarketCannotBeReached_AnswersWithNoQuotesRatherThanFailing()
    {
        await Host.ConfirmCurrencyAsync();
        await Host.SetMarketKeyAsync();
        await Host.AddBuyItemViaDbAsync(Game.Cs2, "AK-47 | Redline (Field-Tested)");
        Host.Wire.Given(Request.Create().UsingAnyMethod()).RespondWith(Response.Create().WithStatusCode(400));

        var response = await Client.GetAsync("/api/buying/market");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await response.Content.ReadFromJsonAsync<Dictionary<Guid, object>>(), Is.Empty);
        }
    }

    [Test]
    public async Task ARuleTheDomainRefuses_IsA422ProblemNamingTheFieldAndTheReason()
    {
        var response = await Client.PostAsJsonAsync("/api/profiles", new { Name = "   " });
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(problem!.Detail, Is.Not.Empty);
            Assert.That(problem.Errors.Single().Field, Is.EqualTo("name"));
        }
    }
}