using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Sending;

public sealed record PendingConfirmation(
    string Id,
    string Type,
    string CreatorId,
    string Nonce,
    string? Headline = null,
    IReadOnlyList<string>? Summary = null,
    string? Icon = null,
    DateTimeOffset? CreatedAt = null);

public sealed record ExpectedTrade(string TradeOfferId, string BotId, TradeDirection Direction, OperatorId Operator);

public enum TradeDirection { In, Out }

public sealed record ConfirmationDecision(PendingConfirmation Confirmation, ConfirmationKind Kind, ExpectedTrade? Match)
{
    public bool Allowed => Match is not null;
}

public static class SteamConfirmationType
{
    public const string Trade = "2";

    // Listing an item for sale. Long-standing and documented by every community client.
    public const string MarketListing = "3";

    // Buying on the Community Market. Undocumented by Valve and absent from the community enums, which stop at 3.
    // Identified from a live confirmation carrying headline "Community Market" and summary "Purchase confirmation
    // needed". Note Steam labels this one type_name "Account Security" - that is its coarse category for a spend
    // prompt, and it is NOT related to the numeric list below.
    public const string MarketPurchase = "12";

    private const string MarketHeadline = "Community Market";

    private static readonly string[] Market = [MarketListing, MarketPurchase];

    // Numeric types Steam uses for account changes, which are the user's business and not the bot's. Nothing to do
    // with the type_name string: a market purchase reports that same name and must still reach the review list.
    private static readonly string[] AccountSecurity = ["4", "5", "6", "9"];

    public static ConfirmationKind? ToKind(PendingConfirmation confirmation)
    {
        if (confirmation.Type == Trade)
        {
            return ConfirmationKind.Trade;
        }

        if (AccountSecurity.Contains(confirmation.Type))
        {
            return null;
        }

        return IsMarket(confirmation) ? ConfirmationKind.Market : ConfirmationKind.Other;
    }

    // Either signal is enough, because each covers the other's blind spot. The headline alone was wrong: mobileconf
    // has no language parameter, so Steam returns it in the account's language and a Ukrainian or Russian account
    // never matched the English string - its market confirmations were filed as "Other". The number alone would miss
    // a market type Steam adds next. Neither can auto-confirm anything, so a false positive only changes the label.
    private static bool IsMarket(PendingConfirmation confirmation) =>
        Market.Contains(confirmation.Type)
        || string.Equals(confirmation.Headline, MarketHeadline, StringComparison.OrdinalIgnoreCase);
}

public static class TradeVerifier
{
    public static IReadOnlyList<ConfirmationDecision> Verify(
        IEnumerable<PendingConfirmation> pending,
        IEnumerable<ExpectedTrade> expected)
    {
        var byOfferId = new Dictionary<string, ExpectedTrade>();
        foreach (var trade in expected)
        {
            if (!string.IsNullOrEmpty(trade.TradeOfferId))
            {
                byOfferId[trade.TradeOfferId] = trade;
            }
        }

        // A Steam trade offer id is server-assigned, globally unique and unforgeable, and for a type==trade
        // confirmation creator_id IS that id — so an id match uniquely identifies the exact offer the market told
        // us to expect. That makes partner/asset re-verification defense-in-depth, not a correctness requirement.
        return [.. pending
            .Select(c => (Confirmation: c, Kind: SteamConfirmationType.ToKind(c)))
            .Where(c => c.Kind is not null)
            .Select(c => new ConfirmationDecision(
                c.Confirmation,
                c.Kind!.Value,
                c.Kind == ConfirmationKind.Trade && byOfferId.TryGetValue(c.Confirmation.CreatorId, out var match) ? match : null))];
    }
}