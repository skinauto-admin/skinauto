using System.Globalization;
using System.Text.Json;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// g_rgWalletInfo, off the legacy inventory page: the only place Steam states this wallet's tick, fee split, per-component
// fee minimum and listing minimum. All four are per-wallet, and the Steam Market probes measured what assuming otherwise costs - on a UAH
// wallet the tick is 1.00, not 0.01, so hardcoded hundredths would have Steam reject or silently round every order.
internal sealed record SteamWallet(
    int CurrencyId,
    long BalanceMinor,
    decimal SteamFeePercent,
    decimal PublisherFeePercent,
    long FeeBaseMinor,
    long FeeMinimumMinor,
    long IncrementMinor,
    long MarketMinimumMinor)
{
    public decimal Balance => SteamUnits.ToMajor(BalanceMinor);

    // The buyer-pays total is a multiple of the increment whenever the payout is, and on a whole-units wallet Steam
    // only accepts whole-unit payouts - so this is the tick on both sides of the conversion.
    public decimal PriceTick => SteamUnits.ToMajor(Math.Max(1, IncrementMinor));

    // The page is HTML with the wallet inlined as one flat JSON object. Returns null for a page Steam served without a
    // wallet - a signed-out response, most often - because that is a session problem for readiness to report, not a
    // parse failure to throw on.
    public static SteamWallet? FromInventoryPage(string html)
    {
        var start = html.IndexOf("g_rgWalletInfo", StringComparison.Ordinal);
        var open = start < 0 ? -1 : html.IndexOf('{', start);
        var close = open < 0 ? -1 : html.IndexOf('}', open);
        if (close < 0)
        {
            return null;
        }

        try
        {
            using var wallet = JsonDocument.Parse(html[open..(close + 1)]);
            var root = wallet.RootElement;
            var currency = Number(root, "wallet_currency");
            return currency is null or 0
                ? null
                : new SteamWallet(
                    (int)currency.Value,
                    (long)(Number(root, "wallet_balance") ?? 0m),
                    Number(root, "wallet_fee_percent") ?? 0m,
                    Number(root, "wallet_publisher_fee_percent_default") ?? 0m,
                    (long)(Number(root, "wallet_fee_base") ?? 0m),
                    (long)(Number(root, "wallet_fee_minimum") ?? 0m),
                    (long)(Number(root, "wallet_currency_increment") ?? 1m),
                    (long)(Number(root, "wallet_market_minimum") ?? 0m));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Steam is inconsistent about quoting these: wallet_currency arrives as a number, the fees and balance as strings.
    private static decimal? Number(JsonElement root, string name) =>
        !root.TryGetProperty(name, out var value)
            ? null
            : value.ValueKind switch
            {
                JsonValueKind.Number => value.GetDecimal(),
                JsonValueKind.String when decimal.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
                _ => null,
            };
}