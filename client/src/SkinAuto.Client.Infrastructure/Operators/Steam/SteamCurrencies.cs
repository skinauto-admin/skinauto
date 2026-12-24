using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Infrastructure.Operators.Steam;

// Steam's ECurrencyCode, which is the only currency identity anything on the market wire carries: no ISO code appears in
// any response, so the wallet's numeric code is translated here or not at all. An unknown code returns null and becomes
// a readiness problem - per Currency.FromCode, a guessed currency misprices every number on screen silently.
internal static class SteamCurrencies
{
    private static readonly Dictionary<int, string> Codes = new()
    {
        [1] = "usd",
        [2] = "gbp",
        [3] = "eur",
        [4] = "chf",
        [5] = "rub",
        [6] = "pln",
        [7] = "brl",
        [8] = "jpy",
        [9] = "nok",
        [10] = "idr",
        [11] = "myr",
        [12] = "php",
        [13] = "sgd",
        [14] = "thb",
        [15] = "vnd",
        [16] = "krw",
        [17] = "try",
        [18] = "uah",
        [19] = "mxn",
        [20] = "cad",
        [21] = "aud",
        [22] = "nzd",
        [23] = "cny",
        [24] = "inr",
        [25] = "clp",
        [26] = "pen",
        [27] = "cop",
        [28] = "zar",
        [29] = "hkd",
        [30] = "twd",
        [31] = "sar",
        [32] = "aed",
        [34] = "ars",
        [35] = "ils",
        [36] = "byn",
        [37] = "kzt",
        [38] = "kwd",
        [39] = "qar",
        [40] = "crc",
        [41] = "uyu",
        // 43 is the retired Croatian kuna: Croatia is on the euro now, but Steam still numbers it and a legacy account may
        // still report it. 33 is deliberately absent - Steam skips it, and inventing a code for it would be a guess.
        [42] = "bgn",
        [43] = "hrk",
        [44] = "czk",
        [45] = "dkk",
        [46] = "huf",
        [47] = "ron",
    };

    public static Currency? TryFrom(int currencyId) =>
        Codes.TryGetValue(currencyId, out var code) ? Currency.FromCode(code) : null;
}