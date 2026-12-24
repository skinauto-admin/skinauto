using Moq;
using SkinAuto.Client.Application.Buying.Commands;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Application.Tests.Buying.Commands;

public class OpenMarketLinkHandlerTests
{
    [TestCase("https://market.csgo.com/item/AK")]
    [TestCase("https://sub.dota2.net/x")]
    [TestCase("https://rust.tm/item/y")]
    // The venue is traded on, so its links open: this host was missing and every Steam "open on market" button was refused.
    [TestCase("https://steamcommunity.com/market/listings/730/G1808209A063004?category_Exterior=WearCategory1")]
    public void Handle_AllowedHost_OpensInBrowser(string url)
    {
        var browser = new Mock<IExternalBrowser>();

        new OpenMarketLinkHandler(browser.Object).Handle(new OpenMarketLinkCommand(url));

        browser.Verify(b => b.Open(It.IsAny<string>()), Times.Once);
    }

    [TestCase("http://market.csgo.com/item/AK")]
    [TestCase("https://evil.com/item/AK")]
    [TestCase("not-a-url")]
    public void Handle_Rejected_ThrowsAndDoesNotOpen(string url)
    {
        var browser = new Mock<IExternalBrowser>();

        Assert.That(() => new OpenMarketLinkHandler(browser.Object).Handle(new OpenMarketLinkCommand(url)),
            Throws.TypeOf<DomainException>());
        browser.Verify(b => b.Open(It.IsAny<string>()), Times.Never);
    }
}