using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Infrastructure.Operators.Tm;

namespace SkinAuto.Client.Integration.Tests.Operators;

public class TmLinkTests
{
    [Test]
    public void Parse_ValidLink_DecodesHashName()
    {
        var (hash, phase) = TmLink.Parse("https://market.csgo.com/item/AK-47%20%7C%20Redline");

        Assert.That(hash, Is.EqualTo("AK-47 | Redline"));
        Assert.That(phase, Is.Null);
    }

    [Test]
    public void Parse_WithPhaseProductQuery_ReturnsPhase()
    {
        var (_, phase) = TmLink.Parse("https://market.csgo.com/item/Doppler?phase-product=Phase%202");

        Assert.That(phase, Is.EqualTo("Phase 2"));
    }

    [Test]
    public void Parse_IgnoresUnrelatedQueryParams_AndReadsPhase()
    {
        var (_, phase) = TmLink.Parse("https://market.csgo.com/item/Doppler?ref=x&phase-product=Phase%204");

        Assert.That(phase, Is.EqualTo("Phase 4"));
    }

    [Test]
    public void Parse_BlankPhaseValue_ReturnsNullPhase()
    {
        var (hash, phase) = TmLink.Parse("https://market.csgo.com/item/Doppler?phase-product=");

        Assert.That(hash, Is.EqualTo("Doppler"));
        Assert.That(phase, Is.Null);
    }

    [Test]
    public void Parse_TrailingSlash_UsesLastMeaningfulSegment()
    {
        var (hash, _) = TmLink.Parse("https://market.csgo.com/item/Glock/");

        Assert.That(hash, Is.EqualTo("Glock"));
    }

    [TestCase(null)]
    [TestCase("not a url")]
    [TestCase("ftp://market.csgo.com/item/x")]
    public void Parse_InvalidScheme_Throws(string? link) =>
        Assert.That(() => TmLink.Parse(link), Throws.TypeOf<DomainException>());

    [Test]
    public void Parse_NoItemSegment_Throws() =>
        Assert.That(() => TmLink.Parse("https://market.csgo.com"), Throws.TypeOf<DomainException>());

    [TestCase("https://market.csgo.com/en/")]
    [TestCase("https://market.csgo.com/ru")]
    [TestCase("https://market.csgo.com/pt-br/")]
    [TestCase("https://market.csgo.com/en/item/")]
    public void Parse_StorePageRatherThanItem_Throws(string link) =>
        Assert.That(() => TmLink.Parse(link), Throws.TypeOf<DomainException>());

    [Test]
    public void Parse_ItemUnderALanguage_DecodesHashName()
    {
        var (hash, _) = TmLink.Parse("https://market.csgo.com/en/AK-47%20%7C%20Redline%20(Field-Tested)");

        Assert.That(hash, Is.EqualTo("AK-47 | Redline (Field-Tested)"));
    }
}