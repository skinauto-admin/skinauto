using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Application.Buying.Commands;

public sealed record UpdateBuyItemCommand(
    Guid Id,
    string Name,
    decimal BasePrice,
    decimal MaxPrice,
    bool Capped,
    bool Undercut,
    decimal PriceStep,
    int Quantity,
    bool SnipeEnabled,
    decimal? SnipePrice,
    bool Enabled);

public sealed class UpdateBuyItemHandler(IBuyItemStore store, IOperatorRegistry operators, AccountCurrencySync currencySync, ItemPresenter presenter)
{
    public async Task<BuyItemView> HandleAsync(UpdateBuyItemCommand command, CancellationToken cancellationToken = default)
    {
        var item = await store.GetAsync(command.Id, cancellationToken)
            ?? throw new DomainException(new DomainError("Buy item not found.", nameof(command.Id)));

        if (await currencySync.EnsureAsync(operators.Get(item.Operator), cancellationToken) is not { } currency)
        {
            throw new DomainException(new DomainError(
                UnknownCurrency.Explain(item.Operator), nameof(command.Id)));
        }

        item.Edit(
            command.Name, currency, command.BasePrice, command.MaxPrice, command.Capped, command.Undercut,
            command.PriceStep, command.Quantity, command.SnipeEnabled, command.SnipePrice, command.Enabled);
        await store.UpdateAsync(item, cancellationToken);
        return BuyItemView.From(item, currency, item.IsActive, presenter.For(item.Operator, item.ToRef()));
    }
}