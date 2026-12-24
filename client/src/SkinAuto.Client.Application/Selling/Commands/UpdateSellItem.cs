using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Application.Selling.Commands;

public sealed record UpdateSellItemCommand(
    Guid Id,
    string Name,
    decimal BasePrice,
    decimal MinPrice,
    bool Capped,
    bool Undercut,
    decimal PriceStep,
    int Quantity,
    bool Enabled);

public sealed class UpdateSellItemHandler(ISellItemStore store, IOperatorRegistry operators, AccountCurrencySync currencySync, ItemPresenter presenter)
{
    public async Task<SellItemView> HandleAsync(UpdateSellItemCommand command, CancellationToken cancellationToken = default)
    {
        var item = await store.GetAsync(command.Id, cancellationToken)
            ?? throw new DomainException(new DomainError("Sell item not found.", nameof(command.Id)));

        var op = operators.Get(item.Operator);
        if (await currencySync.EnsureAsync(op, cancellationToken) is not { } currency)
        {
            throw new DomainException(new DomainError(
                UnknownCurrency.Explain(op.Id), nameof(command.Id)));
        }

        item.Edit(
            op.Rules, command.Name, currency, command.BasePrice, command.MinPrice, command.Capped, command.Undercut,
            command.PriceStep, command.Quantity, command.Enabled);
        await store.UpdateAsync(item, cancellationToken);
        return SellItemView.From(item, currency, item.IsActive, presenter.For(item.Operator, item.ToRef()));
    }
}