using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

// TM sends and accepts prices as integer smallest-units, and the divisor is not the currency's real one:
// USD and EUR carry three decimals here, not two. That is this venue's wire encoding, so the domain never sees it.
internal static class TmUnits
{
    public static int ToUnits(decimal amount, Currency currency) =>
        (int)Math.Round(amount * PerMajor(currency), MidpointRounding.AwayFromZero);

    public static decimal FromUnits(decimal units, Currency currency) => units / PerMajor(currency);

    private static int PerMajor(Currency currency) =>
        currency switch
        {
            _ when currency == Currency.Rub => 100,
            _ when currency == Currency.Usd || currency == Currency.Eur => 1000,
            // TM trades in exactly these three. A fourth means the account currency was read wrong, and guessing a divisor
            // would misprice by a factor of ten - worse than refusing the call.
            _ => throw new NotSupportedException($"TM does not price in {currency}."),
        };
}