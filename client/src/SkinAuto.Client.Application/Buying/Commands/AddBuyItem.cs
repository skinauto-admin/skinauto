using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Buying.Commands;

public sealed record AddBuyItemCommand(
    string Link,
    string? Name,
    decimal BasePrice,
    decimal MaxPrice,
    bool Capped,
    bool Undercut,
    decimal PriceStep,
    int Quantity,
    bool SnipeEnabled,
    decimal? SnipePrice);

public sealed class AddBuyItemHandler(IBuyItemStore store, IOperatorRegistry operators, AccountCurrencySync currencySync, ItemPresenter presenter)
{
    public async Task<BuyItemView> HandleAsync(AddBuyItemCommand command, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(command.Link?.Trim(), UriKind.Absolute, out var link))
        {
            throw new DomainException(new DomainError("Enter a full market item link (https://…).", nameof(command.Link)));
        }

        // The link picks the venue, and the venue reads its own link. Nothing looks the item up in a catalogue to
        // guess where it trades: an item pasted from one venue is that venue's item, never matched against another.
        var op = operators.Resolve(link)
            ?? throw new DomainException(new DomainError("No supported market recognises that link.", nameof(command.Link)));
        // Resolved through the venue first where it can: Steam's market addresses a group plus a wear filter, so the link
        // the user pasted only becomes an item after asking it. Parse still has the last word and explains a link that
        // cannot be resolved - and this must match the preview, or an item previews fine and then refuses to save.
        var item = (op as IOperatorLinkResolver is { } resolver
            ? await resolver.ResolveLinkAsync(link, cancellationToken)
            : null) ?? op.Parse(link);

        if (await currencySync.EnsureAsync(op, cancellationToken) is not { } currency)
        {
            throw new DomainException(new DomainError(
                UnknownCurrency.Explain(op.Id), nameof(command.Link)));
        }

        var buyItem = BuyItem.Create(op.Rules, item.OperatorRef, command.Name, item.MarketHashName, item.Variant, command.Link, currency,
            command.BasePrice, command.MaxPrice, command.Capped, command.Undercut, command.PriceStep, command.Quantity, command.SnipeEnabled, command.SnipePrice);
        await store.AddAsync(buyItem, cancellationToken);
        return BuyItemView.From(buyItem, currency, buyItem.IsActive, presenter.For(buyItem.Operator, buyItem.ToRef()));
    }
}