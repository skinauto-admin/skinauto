using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Selling;

// A sell item as it travels in a device backup or a list file; see BuyItemSnapshot for why the currency is kept as saved.
public sealed record SellItemSnapshot(
    OperatorId Operator,
    string? OperatorRef,
    string Name,
    string MarketHashName,
    string? Phase,
    string? MarketLink,
    string Currency,
    decimal BasePrice,
    decimal MinPrice,
    bool Capped,
    bool Undercut,
    decimal PriceStep,
    int Quantity,
    bool Enabled,
    DateTimeOffset? ListedSince = null)
{
    public static SellItemSnapshot From(SellItem item) =>
        new(item.Operator, item.OperatorRef, item.Name, item.MarketHashName, item.Phase, item.MarketLink,
            item.Currency.Code, item.BasePrice, item.MinPrice, item.Capped, item.Undercut, item.PriceStep, item.Quantity, item.Enabled, item.ListedSince);

    public SellItem ToDomain(OperatorRules rules)
    {
        var item = SellItem.Create(
            rules, OperatorRef, Name, MarketHashName, Phase, MarketLink, Domain.Operators.Currency.FromCode(Currency),
            BasePrice, MinPrice, Capped, Undercut, PriceStep, Quantity);
        item.Edit(
            rules, Name, Domain.Operators.Currency.FromCode(Currency), BasePrice, MinPrice, Capped, Undercut, PriceStep,
            Quantity, Enabled);
        if (ListedSince is { } since)
        {
            item.RestoreListedSince(since);
        }

        return item;
    }
}