using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Domain.Operators;

// An ISO-4217 code, not an enum: Steam wallets exist in roughly forty currencies, and a set sized for one venue would
// have to mislabel every currency outside it. Nothing in the domain does arithmetic on the unit — how many minor units
// make a major one is each venue's wire convention — so a validated code is the whole type.
public sealed record Currency
{
    public static readonly Currency Usd = new("usd");

    public static readonly Currency Eur = new("eur");

    public static readonly Currency Rub = new("rub");

    private Currency(string code) => Code = code;

    public string Code { get; }

    // Fails loudly. Falling back to USD, as this did, labels a GBP wallet "usd" and makes every price on screen wrong
    // by the exchange rate with nothing on screen to say so; a currency we cannot read has to surface as a detection
    // failure instead.
    public static Currency FromCode(string? code)
    {
        var trimmed = code?.Trim();
        return trimmed is { Length: 3 } && trimmed.All(char.IsAsciiLetter)
            ? new Currency(trimmed.ToLowerInvariant())
            : throw new DomainException(new DomainError($"'{code}' is not a currency code.", nameof(code)));
    }

    public override string ToString() => Code;
}