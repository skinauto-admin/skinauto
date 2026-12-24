using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Buying;

public sealed record BuyItemView(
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
    decimal MaxPrice,
    bool Capped,
    bool Undercut,
    decimal PriceStep,
    int Quantity,
    bool SnipeEnabled,
    decimal SnipePrice,
    bool Enabled,
    bool Active,
    bool Suppressed,
    ItemPresentation? Presentation)
{
    public static BuyItemView From(BuyItem item, Currency accountCurrency, bool active, ItemPresentation? presentation = null) =>
        new(item.Id, item.Operator, item.OperatorRef, item.Name, item.MarketHashName, item.Phase, item.MarketLink,
            item.Currency.Code, !item.MatchesCurrency(accountCurrency),
            item.BasePrice, item.MaxPrice, item.Capped, item.Undercut, item.PriceStep, item.Quantity, item.SnipeEnabled, item.SnipePrice,
            item.Enabled, active, item.IsSuppressed(accountCurrency, active), presentation);
}