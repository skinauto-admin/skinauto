using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Tests.Support;

// The ladder cases pin pure pricing math, not venue configuration, so they run at one fixed set of rules and say so
// once here instead of repeating it on every call. Tests that care which rules apply pass OperatorRules explicitly.
internal static class LadderRules
{
    public static BidInstruction DecideBid(this BuyItem item, IReadOnlyList<BookLevel> bids, decimal? walletBalance, decimal? currentOrderPrice) =>
        item.DecideBid(bids, walletBalance, currentOrderPrice, TestOperator.Rules());

    public static AskInstruction DecideAsk(this SellItem item, IReadOnlyList<BookLevel> asks, decimal? currentAskPrice, int listedCount = 0) =>
        item.DecideAsk(asks, TestOperator.Rules(), currentAskPrice, listedCount);

    public static decimal EffectiveFloor(this SellItem item) =>
        item.EffectiveFloor(TestOperator.Rules());
}