using SkinAuto.Client.Application.Operators;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Tests.Operators;

public class ItemKeyTests
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";

    [Test]
    public void For_DropsTheVariant_SoTwoPhasesShareOneKey()
    {
        var first = ItemKey.For(OperatorId.Tm, new ItemRef(Hash, "Phase 1", TestOperator.SubVenue));
        var second = ItemKey.For(OperatorId.Tm, new ItemRef(Hash, "Phase 2", TestOperator.SubVenue));

        Assert.That(first, Is.EqualTo(second));
    }

    [Test]
    public void For_KeepsSubVenuesApart()
    {
        var cs2 = ItemKey.For(OperatorId.Tm, new ItemRef(Hash, null, TestOperator.SubVenue));
        var rust = ItemKey.For(OperatorId.Tm, new ItemRef(Hash, null, TestOperator.OtherSubVenue));

        Assert.That(cs2, Is.Not.EqualTo(rust));
    }

    [Test]
    public void ToRef_RoundTripsWithoutAVariant()
    {
        var key = ItemKey.For(OperatorId.Tm, new ItemRef(Hash, "Phase 1", TestOperator.OtherSubVenue));

        Assert.That(key.ToRef(), Is.EqualTo(new ItemRef(Hash, null, TestOperator.OtherSubVenue)));
    }

    [Test]
    public void ForRef_CarriesTheSubVenueTagThrough()
    {
        var key = ItemKey.For(OperatorId.Tm, new ItemRef(Hash, "phase3", TestOperator.OtherSubVenue));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(key.OperatorRef, Is.EqualTo(TestOperator.OtherSubVenue));
            // Hash-level by design: the variant is dropped, because a venue addresses a resting order by hash.
            Assert.That(key.ToRef().Variant, Is.Null);
        }
    }
}