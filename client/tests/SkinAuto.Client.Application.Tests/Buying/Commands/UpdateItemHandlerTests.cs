using Moq;
using SkinAuto.Client.Application.Buying.Commands;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Selling.Commands;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Tests.Buying.Commands;

public class UpdateItemHandlerTests
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";

    private static readonly UpdateBuyItemCommand BuyCommand =
        new(Guid.NewGuid(), "AK", 10m, 12m, true, false, 0.1m, 1, true, null, true);

    private static readonly UpdateSellItemCommand SellCommand =
        new(Guid.NewGuid(), "AK", 12m, 10m, true, false, 0.1m, 1, true);

    [Test]
    public async Task UpdateBuy_Valid_EditsItem_AndReturnsView()
    {
        var item = BuyItem.Create(TestOperator.Rules(), TestOperator.SubVenue, "old", Hash, null, null, Currency.Usd, 5m, 6m, true, false, 0.1m, 1, true, null);
        var store = new Mock<IBuyItemStore>();
        store.Setup(s => s.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(item);

        var view = await new UpdateBuyItemHandler(store.Object, TestOperator.Registry(TestOperator.Create().Object), TestCurrencySync.Confirmed(), Presenter()).HandleAsync(BuyCommand);

        Assert.That(view.Name, Is.EqualTo(BuyCommand.Name));
        store.Verify(s => s.UpdateAsync(item, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task UpdateSell_Valid_EditsItem_AndReturnsView()
    {
        var item = SellItem.Create(TestOperator.Rules(), TestOperator.SubVenue, "old", Hash, null, null, Currency.Usd, 6m, 5m, true, false, 0.1m, 1);
        var store = new Mock<ISellItemStore>();
        store.Setup(s => s.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(item);

        var view = await new UpdateSellItemHandler(store.Object, TestOperator.Registry(TestOperator.Create().Object), TestCurrencySync.Confirmed(), Presenter()).HandleAsync(SellCommand);

        Assert.That(view.Name, Is.EqualTo(SellCommand.Name));
        store.Verify(s => s.UpdateAsync(item, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void UpdateBuy_ItemNotFound_Throws()
    {
        var store = new Mock<IBuyItemStore>();
        store.Setup(s => s.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((BuyItem?)null);

        Assert.That(() => new UpdateBuyItemHandler(store.Object, TestOperator.Registry(TestOperator.Create().Object), TestCurrencySync.Confirmed(), Presenter()).HandleAsync(BuyCommand),
            Throws.TypeOf<DomainException>());
    }

    [Test]
    public void UpdateBuy_CurrencyUnknown_Throws()
    {
        var store = new Mock<IBuyItemStore>();
        store.Setup(s => s.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuyItem.Create(TestOperator.Rules(), TestOperator.SubVenue, "AK", Hash, null, null, Currency.Usd, 10m, 12m, true, false, 0.1m, 1, true, null));

        Assert.That(() => new UpdateBuyItemHandler(store.Object, TestOperator.Registry(TestOperator.Create().Object), TestCurrencySync.Unknown(), Presenter()).HandleAsync(BuyCommand),
            Throws.TypeOf<DomainException>());
    }

    [Test]
    public void UpdateSell_ItemNotFound_Throws()
    {
        var store = new Mock<ISellItemStore>();
        store.Setup(s => s.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((SellItem?)null);

        Assert.That(() => new UpdateSellItemHandler(store.Object, TestOperator.Registry(TestOperator.Create().Object), TestCurrencySync.Confirmed(), Presenter()).HandleAsync(SellCommand),
            Throws.TypeOf<DomainException>());
    }

    [Test]
    public void UpdateSell_CurrencyUnknown_Throws()
    {
        var store = new Mock<ISellItemStore>();
        store.Setup(s => s.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SellItem.Create(TestOperator.Rules(), TestOperator.SubVenue, "AK", Hash, null, null, Currency.Usd, 12m, 10m, true, false, 0.1m, 1));

        Assert.That(() => new UpdateSellItemHandler(store.Object, TestOperator.Registry(TestOperator.Create().Object), TestCurrencySync.Unknown(), Presenter()).HandleAsync(SellCommand),
            Throws.TypeOf<DomainException>());
    }

    private static ItemPresenter Presenter() => TestOperator.Presenter(TestOperator.Create().Object);
}