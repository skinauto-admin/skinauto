namespace SkinAuto.Client.Infrastructure.Operators.Steam;

internal static class SteamMarketBudget
{
    // The Steam Market probes measured 80 authenticated order-book reads in 28s with no throttle - roughly 171/min, and the ceiling was
    // never reached. 300ms leaves a wide margin and still cycles a 50-item watch list in about 15 seconds.
    public static readonly TimeSpan RequestInterval = TimeSpan.FromMilliseconds(300);

    // Ten seconds, the same as market.csgo.com's: the measured budget spaces requests 300ms apart, so this fits a watch
    // list of about thirty before the effective interval stretches past it - and the card says so when it does.
    //
    // Seeds both OperatorRules and the settings row's own default, so a row created by accepting the consent can never
    // hold a zero interval - which the poll loop would read as "poll continuously".
    public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(10);

    // Measured: the inventory page answered 429 while /market/orderbook kept returning 200 in the same minute, so these
    // two hold separate budgets and must not share a limiter - one in cooldown would otherwise stall the other. Writes
    // get their own class for the same reason, and because a throttled write must never hold up the quotes the next
    // decision is priced on.
    public static string EndpointClass(Uri url) => url.AbsolutePath switch
    {
        var path when path.Contains("/inventory", StringComparison.Ordinal) => "inventory",
        var path when path.Contains("buyorder", StringComparison.Ordinal) => "write",
        var path when path.Contains("buylisting", StringComparison.Ordinal) => "write",
        var path when path.Contains("sellitem", StringComparison.Ordinal) => "write",
        var path when path.Contains("removelisting", StringComparison.Ordinal) => "write",
        // ~186 KB a page with no count control, so this shares no budget with the cheap reads the quote loop lives on.
        var path when path.Contains("/market/actions", StringComparison.Ordinal) => "actions",
        _ => "market",
    };
}