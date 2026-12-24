using SkinAuto.Client.Application.Operators;

namespace SkinAuto.Client.Application.Selling.Queries;

public sealed class ListSellItemsHandler(ISellItemStore store, OperatorConfigs configs, IOperatorRegistry operators, ItemPresenter presenter)
{
    public async Task<IReadOnlyList<SellItemView>> HandleAsync(CancellationToken cancellationToken = default)
    {
        var items = await store.ListAsync(cancellationToken);
        var currencies = await configs.CurrenciesAsync(operators.All, cancellationToken);

        return [.. items.Select(item => SellItemView.From(
            item,
            // A venue still detecting its currency has no mismatch to report yet.
            currencies.GetValueOrDefault(item.Operator) ?? item.Currency,
            item.IsActive,
            presenter.For(item.Operator, item.ToRef())))];
    }
}