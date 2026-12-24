using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Buying.Queries;

public sealed class ListBuyItemsHandler(IBuyItemStore store, OperatorConfigs configs, IOperatorRegistry operators, ItemPresenter presenter)
{
    public async Task<IReadOnlyList<BuyItemView>> HandleAsync(CancellationToken cancellationToken = default)
    {
        var items = await store.ListAsync(cancellationToken);
        var currencies = await configs.CurrenciesAsync(operators.All, cancellationToken);

        // A venue still detecting has no mismatch to report yet, so the item's own currency stands in and the row
        // shows unbadged. Active already says it is not trading.
        Currency CurrencyOf(BuyItem item) => currencies.GetValueOrDefault(item.Operator) ?? item.Currency;

        var winners = items
            .Where(i => i.MatchesCurrency(CurrencyOf(i)))
            .GroupBy(i => i.ToKey())
            .Select(g => BuyItem.SelectActive(g))
            .OfType<BuyItem>()
            .Select(w => w.Id)
            .ToHashSet();

        return [.. items.Select(item => BuyItemView.From(item, CurrencyOf(item), winners.Contains(item.Id), presenter.For(item.Operator, item.ToRef())))];
    }
}