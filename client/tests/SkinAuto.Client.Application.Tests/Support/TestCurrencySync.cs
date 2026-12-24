using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Tests.Support;

internal static class TestCurrencySync
{
    public static AccountCurrencySync Confirmed(Currency? currency = null)
    {
        var cache = NewCache();
        foreach (var id in Enum.GetValues<OperatorId>())
        {
            cache.Set(id, currency ?? Currency.Usd);
        }

        return Build(cache);
    }

    public static AccountCurrencySync Unknown() => Build(NewCache());

    // One store per venue, so a config for a venue with no store is simply not found.
    public static OperatorConfigs Configs(params OperatorConfig[] configs) =>
        new([.. configs.Select(Store), .. StoresWithout(configs)]);

    private static IOperatorConfigStore Store(OperatorConfig config)
    {
        var store = new Mock<IOperatorConfigStore>();
        store.SetupGet(s => s.Operator).Returns(config.Operator);
        store.Setup(s => s.FindAsync(It.IsAny<CancellationToken>())).ReturnsAsync(config);
        return store.Object;
    }

    // Every other venue gets an empty store, so ForAsync seeds from the venue's defaults instead of throwing.
    private static IEnumerable<IOperatorConfigStore> StoresWithout(OperatorConfig[] configs)
    {
        foreach (var id in Enum.GetValues<OperatorId>().Where(id => Array.TrueForAll(configs, c => c.Operator != id)))
        {
            var store = new Mock<IOperatorConfigStore>();
            store.SetupGet(s => s.Operator).Returns(id);
            store.Setup(s => s.FindAsync(It.IsAny<CancellationToken>())).ReturnsAsync((OperatorConfig?)null);
            yield return store.Object;
        }
    }

    private static AccountCurrencyCache NewCache() => new(TimeProvider.System);

    // No venue registered, so an unprimed cache has nothing to ask: that is what "currency unknown" means.
    private static AccountCurrencySync Build(AccountCurrencyCache cache) =>
        new(TestOperator.Registry(), Configs(), cache, NullLogger<AccountCurrencySync>.Instance);
}