using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Steam;
using System.Globalization;

namespace SkinAuto.Client.Integration.Tests.Operators;

public class SteamWalletTests
{
    // The shape the Steam Market probes read off a real UAH account: numeric currency, everything else quoted.
    private const string Page = """
        <html><script>
        g_rgWalletInfo = {"wallet_currency":18,"wallet_country":"UA","wallet_state":"","wallet_fee":"1","wallet_fee_minimum":"100","wallet_fee_percent":"0.05","wallet_publisher_fee_percent_default":"0.10","wallet_fee_base":"0","wallet_balance":"24700","wallet_delayed_balance":"0","wallet_max_balance":"8500000","wallet_trade_max_balance":"7650000","wallet_currency_increment":"100","wallet_market_minimum":"100"};
        </script></html>
        """;

    [Test]
    public void Parse_ReadsTheTickAndFeeSplitOffThePage()
    {
        var wallet = SteamWallet.FromInventoryPage(Page);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(wallet!.CurrencyId, Is.EqualTo(18));
            Assert.That(wallet.Balance, Is.EqualTo(247m));
            Assert.That(wallet.SteamFeePercent, Is.EqualTo(0.05m));
            Assert.That(wallet.PublisherFeePercent, Is.EqualTo(0.10m));
            Assert.That(wallet.FeeMinimumMinor, Is.EqualTo(100));
            Assert.That(wallet.MarketMinimumMinor, Is.EqualTo(100));
        }
    }

    // The measurement this whole file exists for: on UAH the tick is a whole hryvnia, not a hundredth of one.
    [Test]
    public void Parse_TickComesFromTheWalletRatherThanBeingAssumedToBeAHundredth() =>
        Assert.That(SteamWallet.FromInventoryPage(Page)!.PriceTick, Is.EqualTo(1m));

    [Test]
    public void Parse_CurrencyIdMapsToAnIsoCode() =>
        Assert.That(SteamCurrencies.TryFrom(SteamWallet.FromInventoryPage(Page)!.CurrencyId), Is.EqualTo(Currency.FromCode("uah")));

    // A currency this build has no code for must surface as undetected, never as a default: mislabelling it makes every
    // price on screen wrong by the exchange rate with nothing to say so.
    [Test]
    public void UnknownCurrencyId_IsNotGuessed() => Assert.That(SteamCurrencies.TryFrom(999), Is.Null);

    // Steam ships no ISO code anywhere on the wire - only a glyph and its own numeric id - so this map is ours, written
    // by hand. A typo would label a wallet with a currency that does not exist, so every entry is checked against the
    // codes .NET knows. It cannot catch a *wrong* assignment; only a real wallet in that currency can.
    [Test]
    public void EveryMappedCurrency_IsARealIsoCode()
    {
        var known = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
            .Select(c =>
            {
                try
                {
                    return new RegionInfo(c.Name).ISOCurrencySymbol;
                }
                catch (ArgumentException)
                {
                    return null;
                }
            })
            .Where(code => code is not null)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Retired, but Steam still numbers it and a legacy account may still report it. Labelling such a wallet with a
        // currency it is not would be worse than labelling it with one the world has moved on from.
        known.Add("hrk");

        var mapped = Enumerable.Range(1, 60).Select(SteamCurrencies.TryFrom).Where(c => c is not null).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mapped, Is.Not.Empty);
            Assert.That(mapped.Select(c => c!.Code), Is.Unique);
            Assert.That(mapped.Select(c => c!.Code).Where(code => !known.Contains(code)), Is.Empty);
        }
    }

    // Steam serves the inventory page to a signed-out caller too, just without a wallet in it.
    [TestCase("<html>nothing here</html>")]
    [TestCase("g_rgWalletInfo = {\"wallet_country\":\"UA\"};")]
    public void Parse_PageWithoutAWallet_IsNullRatherThanAThrow(string html) =>
        Assert.That(SteamWallet.FromInventoryPage(html), Is.Null);
}