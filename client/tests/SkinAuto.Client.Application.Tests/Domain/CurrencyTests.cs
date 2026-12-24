using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Tests.Domain;

public class CurrencyTests
{
    [TestCase("eur", "eur")]
    [TestCase("EUR", "eur")]
    [TestCase(" rub ", "rub")]
    // The point of widening: a wallet currency none of our venues quotes in still round-trips as itself.
    [TestCase("gbp", "gbp")]
    [TestCase("uah", "uah")]
    public void FromCode_NormalisesAnyThreeLetterCode(string code, string expected) =>
        Assert.That(Currency.FromCode(code).Code, Is.EqualTo(expected));

    [TestCase("")]
    [TestCase(null)]
    [TestCase("us")]
    [TestCase("dollars")]
    [TestCase("u$d")]
    public void FromCode_Junk_Throws(string? code) =>
        Assert.That(() => Currency.FromCode(code), Throws.TypeOf<DomainException>());

    [Test]
    public void FromCode_MatchesTheNamedConstants() =>
        Assert.That(Currency.FromCode("USD"), Is.EqualTo(Currency.Usd));

    [Test]
    public void ToString_IsTheCode() =>
        Assert.That($"{Currency.Rub}", Is.EqualTo("rub"));
}