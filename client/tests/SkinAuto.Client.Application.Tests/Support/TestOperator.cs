using Moq;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Tests.Support;

// Coordinators discover a venue by its capability interfaces, so one stand-in has to wear all of them at once.
public interface ITestOperator
    : IOperator, IOperatorQuotes, IOperatorBuying, IOperatorBidding, IOperatorSelling, IOperatorInventory, IOperatorAccount, IOperatorPresence;

// A venue that can price and place orders but cannot report a balance, to pin what happens to an uncapped item.
public interface IWalletlessOperator : IOperator, IOperatorQuotes, IOperatorBuying, IOperatorBidding;

public static class TestOperator
{
    // The application layer never interprets OperatorRef - the owning adapter does - so tests tag sub-venues with
    // opaque values. A real game name here would let a regression that parses the ref as a game pass unnoticed.
    public const string SubVenue = "sub-a";

    public const string OtherSubVenue = "sub-b";

    // TM's real limits, since that is the venue these tests stand in for: 0.50 minimum listing, two decimals.
    public static OperatorRules Rules(OperatorId id = OperatorId.Tm) =>
        new(id, MinListingPrice: 0.5m, PriceTick: 0.01m, SupportsBuyOrders: true, SupportsSnipe: true,
            DefaultPollInterval: TimeSpan.FromSeconds(10), RequestSpacing: TimeSpan.FromMilliseconds(250));

    public static Mock<ITestOperator> Create(OperatorId id = OperatorId.Tm)
    {
        var op = new Mock<ITestOperator>();
        op.SetupGet(o => o.Id).Returns(id);
        op.SetupGet(o => o.Rules).Returns(Rules(id));
        op.Setup(o => o.OwnsRef(It.IsAny<string?>())).Returns(true);
        op.Setup(o => o.RefLabel(It.IsAny<string?>())).Returns((string? venueRef) => venueRef);
        op.Setup(o => o.ItemUrl(It.IsAny<ItemRef>(), It.IsAny<string?>()))
            .Returns((ItemRef item, string? listingId) => new Uri($"https://venue.test/{Uri.EscapeDataString(item.MarketHashName)}"));
        op.Setup(o => o.ImageUrl(It.IsAny<ItemRef>(), It.IsAny<int>()))
            .Returns((ItemRef item, int width) => new Uri($"https://cdn.venue.test/{Uri.EscapeDataString(item.MarketHashName)}/{width}"));
        return op;
    }

    public static ItemPresenter Presenter(params IOperator[] operators) => new(Registry(operators));

    public static IOperatorRegistry Registry(params IOperator[] operators)
    {
        var registry = new Mock<IOperatorRegistry>();
        registry.SetupGet(r => r.All).Returns([.. operators]);
        registry.Setup(r => r.Get(It.IsAny<OperatorId>())).Returns((OperatorId id) => operators.First(o => o.Id == id));
        registry.Setup(r => r.Resolve(It.IsAny<Uri>())).Returns((Uri link) => operators.FirstOrDefault(o => o.Owns(link)));
        registry.Setup(r => r.ReadyAsync(It.IsAny<CancellationToken>())).ReturnsAsync([.. operators]);
        return registry.Object;
    }
}