using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Bot.Coordinators;

internal static partial class AutoSellCoordinatorLog
{
    [LoggerMessage(EventId = 2100, Level = LogLevel.Information, Message = "Listed {Operator} {Hash} at {Price} (qty {Quantity})")]
    public static partial void SaleListed(this ILogger logger, OperatorId @operator, string hash, decimal price, int quantity);

    [LoggerMessage(EventId = 2101, Level = LogLevel.Information, Message = "Repriced {Operator} {Hash} to {Price}")]
    public static partial void SaleRepriced(this ILogger logger, OperatorId @operator, string hash, decimal price);

    [LoggerMessage(EventId = 2102, Level = LogLevel.Information, Message = "Removed listing {Operator} {Hash}")]
    public static partial void SaleRemoved(this ILogger logger, OperatorId @operator, string hash);

    [LoggerMessage(EventId = 2103, Level = LogLevel.Information, Message = "Sold {Operator} {Hash} at {Price}; {Remaining} left")]
    public static partial void SaleRecorded(this ILogger logger, OperatorId @operator, string hash, decimal price, int remaining);

    [LoggerMessage(EventId = 2104, Level = LogLevel.Warning, Message = "Auto-sell cycle failed for {Operator}")]
    public static partial void SellOperatorFailed(this ILogger logger, OperatorId @operator, Exception exception);

    [LoggerMessage(EventId = 2105, Level = LogLevel.Information, Message = "Cleared all listings for {Operator} ({Count})")]
    public static partial void SalesCleared(this ILogger logger, OperatorId @operator, int count);

    // Suppressed by the reprice window rather than by the pricing rule, which is a different thing to see in a log: the
    // ask is not where the decision wants it and will move on the next cycle past the window.
    [LoggerMessage(EventId = 2108, Level = LogLevel.Debug, Message = "Reprice too soon {Operator} {Hash}: holding {CurrentAsk}, wanted {Wanted}")]
    public static partial void RepriceTooSoon(this ILogger logger, OperatorId @operator, string hash, decimal? currentAsk, decimal wanted);

    // The venue would not take the new price. Information rather than warning: TM's rate limit is the common cause and
    // the next cycle simply tries again - but it has to be visible, because from the outside a refused reprice and a
    // held one look identical.
    [LoggerMessage(EventId = 2107, Level = LogLevel.Information, Message = "Reprice refused {Operator} {Hash}: still at {CurrentAsk}, wanted {Wanted}")]
    public static partial void SaleRepriceRefused(this ILogger logger, OperatorId @operator, string hash, decimal? currentAsk, decimal wanted);

    // The venue answered the offer list with a refusal. Information, not a warning: a rate limit is the common cause and
    // the next sweep asks again - but silence here looks exactly like an item nothing is happening to.
    [LoggerMessage(EventId = 2108, Level = LogLevel.Information, Message = "Ask book unreadable {Operator} {Hash}: left alone this pass")]
    public static partial void AskBookUnreadable(this ILogger logger, OperatorId @operator, string hash);

    // Why a listing did or did not move. Without the ladder next to the verdict, a held ask is indistinguishable from a
    // book we never saw, and the two have opposite fixes. `rival` is the ladder entry we priced against: empty means the
    // only thing at our price was judged to be our own listing, which is the one reading the ladder alone cannot settle
    // when a rival ties us at it.
    [LoggerMessage(EventId = 2106, Level = LogLevel.Debug, Message = "Ask decision {Operator} {Hash}: ours={CurrentAsk} listed={Listed} undercut={Undercut} asks=[{Asks}] rival={Rival} -> {Action} {Price}")]
    public static partial void AskDecided(this ILogger logger, OperatorId @operator, string hash, decimal? currentAsk, int listed, bool undercut, string asks, decimal? rival, AskAction action, decimal price);
}