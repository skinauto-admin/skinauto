using SkinAuto.Client.Infrastructure.Operators.Steam;

namespace SkinAuto.Client.Integration.Tests.Operators;

public class SteamMarketLinkTests
{
    [Test]
    public void Parse_DecodesTheHashNameOutOfThePath()
    {
        var parsed = SteamMarketLink.TryParse(new Uri("https://steamcommunity.com/market/listings/730/AK-47%20%7C%20Redline%20%28Field-Tested%29"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parsed!.Value.AppId, Is.EqualTo(730));
            Assert.That(parsed.Value.MarketHashName, Is.EqualTo("AK-47 | Redline (Field-Tested)"));
        }
    }

    [Test]
    public void Parse_IgnoresSteamsOwnQueryString() =>
        Assert.That(
            SteamMarketLink.TryParse(new Uri("https://steamcommunity.com/market/listings/570/Inscribed%20Blades?filter=x"))!.Value.MarketHashName,
            Is.EqualTo("Inscribed Blades"));

    [TestCase("https://steamcommunity.com/market/listings/9999/Thing")]
    [TestCase("https://steamcommunity.com/market/search?q=Thing")]
    [TestCase("https://market.csgo.com/en/AK-47")]
    [TestCase("https://steamcommunity.com/market/listings/730/")]
    public void Parse_RejectsAnythingThatIsNotAListingForASupportedApp(string link) =>
        Assert.That(SteamMarketLink.TryParse(new Uri(link)), Is.Null);

    // Round trip: the operator hands this URL back to the UI, so an item whose name needs escaping has to survive it.
    [Test]
    public void ItemUrl_IsParsedBackToTheSameItem()
    {
        var url = SteamMarketLink.ItemUrl(730, "★ Karambit | Doppler (Factory New)");

        var parsed = SteamMarketLink.TryParse(url);

        Assert.That(parsed!.Value.MarketHashName, Is.EqualTo("★ Karambit | Doppler (Factory New)"));
    }
}