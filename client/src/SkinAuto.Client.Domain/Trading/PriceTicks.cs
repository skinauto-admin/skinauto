namespace SkinAuto.Client.Domain.Trading;

// A venue only accepts prices that are whole multiples of its tick, and on a whole-unit wallet the tick is the unit
// itself: Steam quotes a UAH market in whole hryvnia, so a target of 224.50 is simply refused. On TM's 0.01 tick this is
// a no-op, which is why nothing needed it until the Steam Market probes.
//
// It lives with the pricing rules rather than in the adapter because rounding is only safe next to the bounds it must
// not cross - an adapter handed a bare price cannot tell whether lowering it breaks the user's own minimum.
public static class PriceTicks
{
    public static decimal Down(decimal price, decimal tick) => tick <= 0 ? price : Math.Floor(price / tick) * tick;

    public static decimal Up(decimal price, decimal tick) => tick <= 0 ? price : Math.Ceiling(price / tick) * tick;

    // Down first, so an undercut stays an undercut and a bid never pays more than was decided - but never through the
    // floor, where the next tick up is taken instead. Null when the tick is too coarse to land anywhere between the two:
    // pricing past either bound is worse than not trading, and a caller can say so.
    public static decimal? Between(decimal price, decimal floor, decimal ceiling, decimal tick)
    {
        var down = Down(price, tick);
        if (down >= floor)
        {
            return down;
        }

        var up = Up(price, tick);
        return up <= ceiling ? up : null;
    }
}