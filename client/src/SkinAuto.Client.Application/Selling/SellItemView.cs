using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Selling;

public sealed record SellItemView(
    Guid Id,
    OperatorId Operator,
    string? OperatorRef,
    string Name,
    string MarketHashName,
    string? Phase,
    string? MarketLink,
    string Currency,
    bool CurrencyMismatch,
    decimal BasePrice,
    decimal MinPrice,
    bool Capped,
    bool Undercut,
    decimal PriceStep,
    int Quantity,
    bool Enabled,
    bool Active,
    ItemPresentation? Presentation)
{
    public static SellItemView From(SellItem item, Currency accountCurrency, bool active, ItemPresentation? presentation = null) =>
        new(item.Id, item.Operator, item.OperatorRef, item.Name, item.MarketHashName, item.Phase, item.MarketLink,
            item.Currency.Code, !item.MatchesCurrency(accountCurrency),
            item.BasePrice, item.MinPrice, item.Capped, item.Undercut, item.PriceStep, item.Quantity,
            item.Enabled, active, presentation);
}