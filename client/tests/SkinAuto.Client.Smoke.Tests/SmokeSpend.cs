namespace SkinAuto.Client.Smoke.Tests;

// The gate every writing stage passes through. A suite that trades for real must refuse a price it was not authorised to
// spend, rather than trusting that the cheapest item is cheap - "cheapest" is whatever the market happens to hold today.
public static class SmokeSpend
{
    public static void Allow(string venue, decimal price, string what)
    {
        RequireConfirmed();

        var ceiling = SmokeSettings.MaxItemPrice(venue);
        if (price > ceiling)
        {
            Assert.Ignore($"{what} trades at {price}, above {venue}'s ceiling of {ceiling}.");
        }

        var cap = SmokeSettings.SpendCap();
        if (cap is null)
        {
            Assert.Ignore($"No spend cap: set {SmokeSettings.SpendCapVariable} before a stage may spend money.");
        }

        if (price > cap)
        {
            // Skipped, not failed: an account whose cheapest item costs more than the cap is a funding situation, not a bug.
            Assert.Ignore($"{what} costs {price}, above the run's cap of {cap}.");
        }
    }

    // A sale spends nothing, but at the lowest ask it gives away value, so it needs the same daily confirmation as a buy.
    public static void RequireConfirmed()
    {
        if (!SmokeSettings.Confirmed())
        {
            Assert.Ignore($"Not confirmed for today: set {SmokeSettings.ConfirmVariable} to {DateTime.UtcNow:yyyy-MM-dd} to let this run trade.");
        }
    }
}