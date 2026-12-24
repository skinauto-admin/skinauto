using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Tests.Domain;

public class ItemRefTests
{
    [Test]
    public void Trims_HashNameAndVariant()
    {
        var item = new ItemRef("  AK-47 | Redline  ", "  Phase 2  ");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(item.MarketHashName, Is.EqualTo("AK-47 | Redline"));
            Assert.That(item.Variant, Is.EqualTo("Phase 2"));
        }
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void BlankVariant_BecomesNull(string? variant) =>
        Assert.That(new ItemRef("AK-47", variant).Variant, Is.Null);

    [TestCase("")]
    [TestCase("   ")]
    public void BlankHashName_Throws(string hashName) =>
        Assert.That(() => new ItemRef(hashName), Throws.TypeOf<DomainException>());

    [Test]
    public void Equality_IsByValue_AndVariantSensitive()
    {
        var ruby = new ItemRef("Doppler", "Ruby");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(new ItemRef("Doppler", "  Ruby "), Is.EqualTo(ruby));
            Assert.That(new ItemRef("Doppler", "Sapphire"), Is.Not.EqualTo(ruby));
            Assert.That(new ItemRef("Doppler"), Is.Not.EqualTo(ruby));
        }
    }
}