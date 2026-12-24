using Microsoft.Extensions.Logging.Abstractions;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Tests.Operators;

public class OperatorRegistryTests
{
    private static OperatorRegistry Registry(params IOperator[] operators) =>
        new(operators, TestCurrencySync.Configs(), NullLogger<OperatorRegistry>.Instance);

    [Test]
    public void All_ExposesEveryRegisteredOperator()
    {
        var registry = Registry(new FakeOperator(OperatorId.Steam), new FakeOperator(OperatorId.Tm));

        Assert.That(registry.All.Select(o => o.Id), Is.EquivalentTo([OperatorId.Steam, OperatorId.Tm]));
    }

    [Test]
    public void Get_ReturnsTheMatchingOperator()
    {
        var registry = Registry(new FakeOperator(OperatorId.Steam), new FakeOperator(OperatorId.Tm));

        Assert.That(registry.Get(OperatorId.Tm).Id, Is.EqualTo(OperatorId.Tm));
    }

    [Test]
    public void Get_Unregistered_Throws()
    {
        var registry = Registry(new FakeOperator(OperatorId.Steam));

        Assert.That(() => registry.Get(OperatorId.Tm), Throws.TypeOf<DomainException>());
    }

    [Test]
    public void Resolve_ReturnsTheOwningOperator()
    {
        var registry = Registry(
            new FakeOperator(OperatorId.Steam, host: "steamcommunity.com"),
            new FakeOperator(OperatorId.Tm, host: "market.csgo.com"));

        var resolved = registry.Resolve(new Uri("https://market.csgo.com/item/AK-47"));

        Assert.That(resolved?.Id, Is.EqualTo(OperatorId.Tm));
    }

    [Test]
    public void Resolve_UnownedLink_ReturnsNull()
    {
        var registry = Registry(new FakeOperator(OperatorId.Tm, host: "market.csgo.com"));

        Assert.That(registry.Resolve(new Uri("https://buff.163.com/goods/1")), Is.Null);
    }

    [Test]
    public void Resolve_TwoOperatorsClaimingOneLink_Throws()
    {
        var registry = Registry(
            new FakeOperator(OperatorId.Steam, host: "market.csgo.com"),
            new FakeOperator(OperatorId.Tm, host: "market.csgo.com"));

        Assert.That(() => registry.Resolve(new Uri("https://market.csgo.com/item/AK-47")), Throws.TypeOf<DomainException>());
    }

    [Test]
    public async Task ReadyAsync_ReturnsOnlyReadyOperators()
    {
        var registry = Registry(
            new FakeOperator(OperatorId.Steam),
            new FakeOperator(OperatorId.Tm, readiness: new OperatorReadiness(true, false, [])));

        var ready = await registry.ReadyAsync();

        Assert.That(ready.Select(o => o.Id), Is.EqualTo([OperatorId.Steam]));
    }

    [Test]
    public async Task ReadyAsync_OneOperatorThrowing_StillReturnsTheHealthyOnes()
    {
        var registry = Registry(
            new FakeOperator(OperatorId.Tm, throws: true),
            new FakeOperator(OperatorId.Steam));

        var ready = await registry.ReadyAsync();

        Assert.That(ready.Select(o => o.Id), Is.EqualTo([OperatorId.Steam]));
    }

    private sealed class FakeOperator(
        OperatorId id,
        string? host = null,
        OperatorReadiness? readiness = null,
        bool throws = false) : IOperator
    {
        public OperatorId Id => id;

        public OperatorRules Rules { get; } = new(id, MinListingPrice: 0.5m, PriceTick: 0.01m, SupportsBuyOrders: true, SupportsSnipe: false, DefaultPollInterval: TimeSpan.FromSeconds(10), RequestSpacing: TimeSpan.FromMilliseconds(250));

        public bool Owns(Uri itemLink) => host is not null && itemLink.Host == host;

        public ItemRef Parse(Uri itemLink) => new(itemLink.Segments[^1]);

        public bool OwnsRef(string? operatorRef) => true;

        public string? RefLabel(string? operatorRef) => operatorRef;

        public Uri ItemUrl(ItemRef item, string? listingId = null) => new($"https://{host}/item/{item.MarketHashName}");

        public Uri ImageUrl(ItemRef item, int width) => new($"https://cdn.{host}/{width}/{item.MarketHashName}.png");

        public Task<OperatorReadiness> CheckReadinessAsync(CancellationToken cancellationToken = default) =>
            throws
                ? throw new InvalidOperationException("venue down")
                : Task.FromResult(readiness ?? new OperatorReadiness(true, true, []));
    }
}