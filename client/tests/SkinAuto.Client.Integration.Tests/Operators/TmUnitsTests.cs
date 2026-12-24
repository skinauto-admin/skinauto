using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Operators.Tm;

namespace SkinAuto.Client.Integration.Tests.Operators;

public class TmUnitsTests
{
    [TestCase(1.25, "usd", 1250)]
    [TestCase(1.25, "eur", 1250)]
    [TestCase(1.25, "rub", 125)]
    [TestCase(0.015, "rub", 2)]
    public void ToUnits_UsesTheVenuesDivisor(decimal amount, string code, int expected) =>
        Assert.That(TmUnits.ToUnits(amount, Currency.FromCode(code)), Is.EqualTo(expected));

    [TestCase(1250, "usd", 1.25)]
    [TestCase(125, "rub", 1.25)]
    public void FromUnits_IsTheInverse(decimal units, string code, decimal expected) =>
        Assert.That(TmUnits.FromUnits(units, Currency.FromCode(code)), Is.EqualTo(expected));

    // TM quotes in three currencies. Treating a fourth as one of them would misprice by a factor of ten.
    [Test]
    public void ToUnits_CurrencyTheVenueDoesNotQuoteIn_Throws() =>
        Assert.That(() => TmUnits.ToUnits(1.25m, Currency.FromCode("gbp")), Throws.TypeOf<NotSupportedException>());
}