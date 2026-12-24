using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Operators;

// Seeds a missing config from the venue's own defaults, so no caller has to treat "no row yet" as a second state, and
// hands back the same instance for the same venue all scope long: the currency is detected on one caller's read and
// has to be visible to the next one's.
public sealed class OperatorConfigs(IEnumerable<IOperatorConfigStore> stores)
{
    private readonly Dictionary<OperatorId, OperatorConfig> _resolved = [];

    public async Task<OperatorConfig> ForAsync(IOperator @operator, CancellationToken cancellationToken = default)
    {
        if (_resolved.TryGetValue(@operator.Id, out var known))
        {
            return known;
        }

        // Seeded but not written: a read must not write.
        var config = await Store(@operator.Id).FindAsync(cancellationToken) ?? OperatorConfig.ForVenue(@operator.Rules);
        _resolved[@operator.Id] = config;
        return config;
    }

    public Task SaveAsync(OperatorConfig config, CancellationToken cancellationToken = default) =>
        Store(config.Operator).SaveAsync(config, cancellationToken);

    public async Task<IReadOnlyList<OperatorConfig>> ForAllAsync(IEnumerable<IOperator> operators, CancellationToken cancellationToken = default)
    {
        var configs = new List<OperatorConfig>();
        foreach (var op in operators)
        {
            configs.Add(await ForAsync(op, cancellationToken));
        }

        return configs;
    }

    // Straight from config, so a list query never reaches the network. Venues still detecting are absent.
    public async Task<IReadOnlyDictionary<OperatorId, Currency>> CurrenciesAsync(
        IEnumerable<IOperator> operators, CancellationToken cancellationToken = default)
    {
        var currencies = new Dictionary<OperatorId, Currency>();
        foreach (var config in await ForAllAsync(operators, cancellationToken))
        {
            if (config.Currency is { } currency)
            {
                currencies[config.Operator] = currency;
            }
        }

        return currencies;
    }

    private IOperatorConfigStore Store(OperatorId @operator) =>
        stores.FirstOrDefault(s => s.Operator == @operator)
        ?? throw new DomainException(new DomainError($"No settings store is registered for {@operator}."));
}