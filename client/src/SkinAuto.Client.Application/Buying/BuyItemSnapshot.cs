using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Buying;

// A buy item as it travels in a device backup or a list file. The prices are in the currency they were saved in, not the
// currency the receiving account turns out to trade in - the coordinators already skip an item whose currency does not
// match the account, and the card says so.
public sealed record BuyItemSnapshot(
    OperatorId Operator,
    string? OperatorRef,
    string Name,
    string MarketHashName,
    string? Phase,
    string? MarketLink,
    string Currency,
    decimal BasePrice,
    decimal MaxPrice,
    bool Capped,
    bool Undercut,
    decimal PriceStep,
    int Quantity,
    bool SnipeEnabled,
    decimal SnipePrice,
    bool Enabled,
    // Optional so backups and files written before it was carried still read; missing means "from now".
    DateTimeOffset? ActiveSince = null)
{
    public static BuyItemSnapshot From(BuyItem item) =>
        new(item.Operator, item.OperatorRef, item.Name, item.MarketHashName, item.Phase, item.MarketLink,
            item.Currency.Code, item.BasePrice, item.MaxPrice, item.Capped, item.Undercut, item.PriceStep,
            item.Quantity, item.SnipeEnabled, item.SnipePrice, item.Enabled, item.ActiveSince);

    public BuyItem ToDomain(OperatorRules rules)
    {
        var item = BuyItem.Create(
            rules, OperatorRef, Name, MarketHashName, Phase, MarketLink, Domain.Operators.Currency.FromCode(Currency),
            BasePrice, MaxPrice, Capped, Undercut, PriceStep, Quantity, SnipeEnabled, SnipePrice);
        item.Edit(
            Name, Domain.Operators.Currency.FromCode(Currency), BasePrice, MaxPrice, Capped, Undercut, PriceStep,
            Quantity, SnipeEnabled, SnipePrice, Enabled);
        if (ActiveSince is { } since)
        {
            item.RestoreActiveSince(since);
        }

        return item;
    }
}