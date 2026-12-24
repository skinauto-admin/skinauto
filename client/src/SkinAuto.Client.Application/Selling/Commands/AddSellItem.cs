using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Selling.Commands;

public sealed record AddSellItemCommand(
    OperatorId Operator,
    string? OperatorRef,
    string MarketHashName,
    string? Phase,
    string? Name,
    decimal BasePrice,
    decimal MinPrice,
    bool Capped,
    bool Undercut,
    decimal PriceStep,
    int Quantity);

public sealed class AddSellItemHandler(ISellItemStore store, IOperatorRegistry operators, AccountCurrencySync currencySync, ItemPresenter presenter)
{
    public async Task<SellItemView> HandleAsync(AddSellItemCommand command, CancellationToken cancellationToken = default)
    {
        var op = operators.Get(command.Operator);
        if (!op.OwnsRef(command.OperatorRef))
        {
            throw new DomainException(new DomainError("That market doesn't have a section for this item.", nameof(command.OperatorRef)));
        }

        if (await currencySync.EnsureAsync(op, cancellationToken) is not { } currency)
        {
            throw new DomainException(new DomainError(
                UnknownCurrency.Explain(op.Id), nameof(command.MarketHashName)));
        }

        if (await store.FindAsync(new ItemKey(command.Operator, command.MarketHashName, command.OperatorRef), cancellationToken) is not null)
        {
            throw new DomainException(new DomainError("You're already selling this item.", nameof(command.MarketHashName)));
        }

        var item = SellItem.Create(
            op.Rules, command.OperatorRef, command.Name, command.MarketHashName, command.Phase, null, currency,
            command.BasePrice, command.MinPrice, command.Capped, command.Undercut, command.PriceStep, command.Quantity);
        await store.AddAsync(item, cancellationToken);
        return SellItemView.From(item, currency, item.IsActive, presenter.For(item.Operator, item.ToRef()));
    }
}