using SkinAuto.Client.Integration.Tests.Harness;
using System.Net;

namespace SkinAuto.Client.Integration.Tests.Help;

public class OpenHelpLinkEndpointTests : IntegrationTest
{
    [TestCase("docs", "https://site.test/docs")]
    [TestCase("faq", "https://site.test/faq")]
    public async Task Open_KnownPage_LaunchesItOnTheSite(string target, string expected)
    {
        var response = await Client.PostAsync($"/api/help/open/{target}", null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(Host.Browser.Opened, Is.EqualTo([expected]));
        }
    }

    [Test]
    public async Task Open_Support_OpensTheIssueTracker()
    {
        var response = await Client.PostAsync("/api/help/open/support", null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(Host.Browser.Opened, Is.EqualTo(["https://issues.test"]));
        }
    }

    [Test]
    public async Task Open_IsCaseInsensitive_BecauseTheRouteIsTypedByHand()
    {
        var response = await Client.PostAsync("/api/help/open/FAQ", null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(Host.Browser.Opened, Is.EqualTo(["https://site.test/faq"]));
        }
    }

    [Test]
    public async Task Open_UnknownPage_IsRefused_AndOpensNothing()
    {
        var response = await Client.PostAsync("/api/help/open/https:%2F%2Fevil.test", null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(Host.Browser.Opened, Is.Empty);
        }
    }
}