using SkinAuto.Client.Infrastructure.Operators.Tm;
using System.Text;

namespace SkinAuto.Client.Integration.Tests.Operators;

public sealed class TmFeedFrameTests
{
    private static IEnumerable<TestCaseData> ReadableFrames()
    {
        yield return new TestCaseData("""{"name_id":42,"price":12345}""").SetArgDisplayNames("name_id and price");
        yield return new TestCaseData("""{"i":42,"p":12345}""").SetArgDisplayNames("short names");
        yield return new TestCaseData("""{"id":"42","price":"12345"}""").SetArgDisplayNames("numbers as strings");
        yield return new TestCaseData("""{"name_id":42,"price":0,"p":12345}""").SetArgDisplayNames("zero price falls through to the next name");
    }

    private static IEnumerable<TestCaseData> UnreadableFrames()
    {
        yield return new TestCaseData("{not json").SetArgDisplayNames("malformed");
        yield return new TestCaseData("[1,2]").SetArgDisplayNames("an array");
        yield return new TestCaseData("""{"price":100}""").SetArgDisplayNames("no item id");
        yield return new TestCaseData("""{"name_id":42}""").SetArgDisplayNames("no price");
        yield return new TestCaseData("""{"name_id":42,"price":0}""").SetArgDisplayNames("zero price");
        yield return new TestCaseData("""{"name_id":42,"price":-5}""").SetArgDisplayNames("negative price");
        yield return new TestCaseData("""{"name_id":"abc","price":100}""").SetArgDisplayNames("non-numeric id");
        yield return new TestCaseData("""{"name_id":42,"price":"cheap"}""").SetArgDisplayNames("non-numeric price");
    }

    [TestCaseSource(nameof(ReadableFrames))]
    public void Read_FindsTheItemAndItsPrice(string json)
    {
        var frame = TmFeedFrame.Read(Encoding.UTF8.GetBytes(json));

        Assert.That(frame, Is.EqualTo(((long)42, 12345m)));
    }

    [TestCaseSource(nameof(UnreadableFrames))]
    public void Read_ReturnsNothingForAFrameItCannotUse(string json)
    {
        Assert.That(TmFeedFrame.Read(Encoding.UTF8.GetBytes(json)), Is.Null);
    }

    [Test]
    public void Read_KeepsFractionalUnits()
    {
        Assert.That(TmFeedFrame.Read("""{"name_id":1,"price":"1234.5"}"""u8.ToArray())?.PriceUnits, Is.EqualTo(1234.5m));
    }
}