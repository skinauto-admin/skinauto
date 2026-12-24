namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// Steam quotes buyer-pays prices and takes its cut out of the seller's side, so gross and net differ by roughly 15% *of
// net*. The two directions are not each other's inverse in closed form: every component is floored at its own minimum
// and rounded up to the wallet's increment, which makes the forward conversion a staircase. The Steam Market probes measured both ends -
// a 195.00 payout costs the buyer 225.00, and a 1.00 payout costs 3.00, because down there the minimum is the whole fee.
internal sealed class SteamFees(SteamWallet wallet)
{
    public long BuyerPays(long netMinor) => netMinor + FeeOn(netMinor);

    // The cheapest listing anyone can place, in the buyer-pays terms the engine prices in. wallet_market_minimum is what
    // the *seller* must receive, and the fee minimums triple it: 1.00 net is 3.00 to the buyer on a UAH wallet.
    public decimal GrossMinListingPrice() => SteamUnits.ToMajor(BuyerPays(wallet.MarketMinimumMinor));

    // What a sale at this price actually pays out. Display only - the pricing rules never see it - but the user has to
    // be told, because on Steam it is about 15% below what they typed and much further below it on a cheap item.
    public decimal NetPayout(decimal grossPrice) => SteamUnits.ToMajor(NetFrom(SteamUnits.ToMinor(grossPrice)));

    public long FeeOn(long netMinor) =>
        netMinor <= 0
            ? 0
            : Component(netMinor, wallet.SteamFeePercent) + wallet.FeeBaseMinor + Component(netMinor, wallet.PublisherFeePercent);

    // The largest payout whose buyer total still fits inside this gross price. Binary search rather than dividing by
    // 1.15: only the forward conversion's own inverse lands on a price Steam would actually have charged.
    public long NetFrom(long grossMinor)
    {
        if (grossMinor <= 0 || BuyerPays(1) > grossMinor)
        {
            return 0;
        }

        long low = 1, high = grossMinor;
        while (low < high)
        {
            var mid = low + ((high - low + 1) / 2);
            if (BuyerPays(mid) <= grossMinor)
            {
                low = mid;
            }
            else
            {
                high = mid - 1;
            }
        }

        return low;
    }

    // The percentage rounded to the *nearest* price the wallet can express, then floored at the minimum. Fitted to 20
    // live listing rows plus the 195.00 row the Steam Market probes measured earlier; ceiling and floor each match only about half of
    // them. On a 1124.00 listing the difference is 2.00, which is small until it decides whether a sale clears MinProfit.
    //
    // The minimum is what dominates a cheap item: at 1.00 the percentage rounds to nothing and the fee is the floor
    // twice over, which is why a 1.00 payout costs the buyer 3.00.
    private long Component(long netMinor, decimal percent)
    {
        var increment = Math.Max(1, wallet.IncrementMinor);
        var rounded = (long)Math.Round(netMinor * percent / increment, MidpointRounding.AwayFromZero) * increment;
        return Math.Max(rounded, wallet.FeeMinimumMinor);
    }
}