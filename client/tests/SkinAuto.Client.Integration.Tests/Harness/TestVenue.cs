using Moq;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Integration.Tests.Harness;

// A stand-in venue for the few integration tests that drive a coordinator directly rather than through the host.
public interface ITestVenue : IOperator, IOperatorTrades, IOperatorHandover, IOperatorBuying, IOperatorBidding, IOperatorPresence;

public static class TestVenue
{
    public static Mock<ITestVenue> Create(OperatorId id = OperatorId.Tm)
    {
        var venue = new Mock<ITestVenue>();
        venue.SetupGet(o => o.Id).Returns(id);
        return venue;
    }

    public static IOperatorRegistry Registry(params IOperator[] operators)
    {
        var registry = new Mock<IOperatorRegistry>();
        registry.SetupGet(r => r.All).Returns([.. operators]);
        registry.Setup(r => r.Get(It.IsAny<OperatorId>())).Returns((OperatorId id) => operators.First(o => o.Id == id));
        registry.Setup(r => r.ReadyAsync(It.IsAny<CancellationToken>())).ReturnsAsync([.. operators]);
        return registry.Object;
    }
}