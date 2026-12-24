using Moq;
using SkinAuto.Client.Application.Buying.Commands;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Tests.Buying.Commands;

public class AddBuyItemHandlerTests
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";
    private const string Link = "https://market.csgo.com/en/Rifle/AK-47/AK-47%20%7C%20Redline%20(Field-Tested)";
    private const string DopplerLink = "https://market.csgo.com/en/Pistol/Glock-18/Glock-18%20%7C%20Gamma%20Doppler%20(Field-Tested)?phase-product=phase3";

    [Test]
    public async Task Add_TakesTheItemFromTheOwningOperator_DefaultsNameToHash_AndStores()
    {
        var store = new Mock<IBuyItemStore>();
        var handler = new AddBuyItemHandler(store.Object, Owning(), TestCurrencySync.Confirmed(), Presenter());

        var view = await handler.HandleAsync(new AddBuyItemCommand(Link, null, 10m, 12m, true, false, 0.1m, 1, false, null));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(view.OperatorRef, Is.EqualTo(TestOperator.SubVenue));
            Assert.That(view.MarketHashName, Is.EqualTo(Hash));
            Assert.That(view.Name, Is.EqualTo(Hash));
        }

        store.Verify(s => s.AddAsync(It.Is<BuyItem>(w => w.OperatorRef == TestOperator.SubVenue && w.Phase == null), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Add_KeepsTheVariantTheOperatorRead()
    {
        var store = new Mock<IBuyItemStore>();
        var handler = new AddBuyItemHandler(store.Object, Owning(), TestCurrencySync.Confirmed(), Presenter());

        var view = await handler.HandleAsync(new AddBuyItemCommand(DopplerLink, null, 10m, 12m, true, false, 0.1m, 1, false, null));

        Assert.That(view.Phase, Is.EqualTo("phase3"));
        store.Verify(s => s.AddAsync(It.Is<BuyItem>(w => w.Phase == "phase3"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void Add_LinkNoOperatorClaims_ThrowsAndDoesNotStore()
    {
        var store = new Mock<IBuyItemStore>();
        var op = TestOperator.Create();
        op.Setup(o => o.Owns(It.IsAny<Uri>())).Returns(false);
        var handler = new AddBuyItemHandler(store.Object, TestOperator.Registry(op.Object), TestCurrencySync.Confirmed(), Presenter());

        Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync(new AddBuyItemCommand(Link, null, 10m, 12m, true, false, 0.1m, 1, false, null)));
        store.Verify(s => s.AddAsync(It.IsAny<BuyItem>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public void Add_InvalidLink_Throws()
    {
        var handler = new AddBuyItemHandler(Mock.Of<IBuyItemStore>(), Owning(), TestCurrencySync.Confirmed(), Presenter());

        Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync(new AddBuyItemCommand("not-a-url", null, 10m, 12m, true, false, 0.1m, 1, false, null)));
    }

    [Test]
    public void Add_CurrencyNotDetected_ThrowsAndDoesNotStore()
    {
        var store = new Mock<IBuyItemStore>();
        var handler = new AddBuyItemHandler(store.Object, Owning(), TestCurrencySync.Unknown(), Presenter());

        Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync(new AddBuyItemCommand(Link, null, 10m, 12m, true, false, 0.1m, 1, false, null)));
        store.Verify(s => s.AddAsync(It.IsAny<BuyItem>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // Stands in for the real adapter: claims every link and reads it the way TM does, stamping its game.
    private static IOperatorRegistry Owning()
    {
        var op = TestOperator.Create();
        op.Setup(o => o.Owns(It.IsAny<Uri>())).Returns(true);
        // Reads the link the way the TM adapter does: hash name from the last segment, variant from ?phase-product=.
        op.Setup(o => o.Parse(It.IsAny<Uri>())).Returns((Uri link) => new ItemRef(
            Uri.UnescapeDataString(link.Segments[^1].Trim('/')),
            link.Query.Contains("phase-product=") ? link.Query.Split("phase-product=")[^1] : null,
            TestOperator.SubVenue));
        return TestOperator.Registry(op.Object);
    }

    private static ItemPresenter Presenter() => TestOperator.Presenter(TestOperator.Create().Object);
}