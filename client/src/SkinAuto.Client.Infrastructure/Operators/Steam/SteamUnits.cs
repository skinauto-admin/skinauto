namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// Steam quotes every amount as an integer hundredth of the wallet's major unit - including currencies with no subunit of
// their own, where it simply demands multiples of 100. So the divisor never varies; what varies per wallet is the *tick*,
// and that comes off wallet_currency_increment on SteamWallet.
internal static class SteamUnits
{
    private const int PerMajor = 100;

    public static decimal ToMajor(long minor) => (decimal)minor / PerMajor;

    public static long ToMinor(decimal major) => (long)Math.Round(major * PerMajor, MidpointRounding.AwayFromZero);
}