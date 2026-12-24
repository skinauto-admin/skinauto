using SkinAuto.Client.Application.Bot.Books;
using SkinAuto.Client.Application.Tests.Support;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Tests.Bot.Books;

public class SellBookTests
{
    private const string Hash = "AK-47 | Redline (Field-Tested)";

    private static readonly ItemKey Key = new(OperatorId.Tm, Hash, TestOperator.SubVenue);

    private static readonly ItemKey Other = new(OperatorId.Tm, "x", TestOperator.OtherSubVenue);

    [Test]
    public void Live_SetThenGet_ReturnsPriceAndCount()
    {
        var book = new LiveSellBook();
        book.Set(Key, 12m, 3);

        Assert.That(book.Get(Key), Is.EqualTo((12m, 3)));
    }

    [Test]
    public void Live_Get_Missing_ReturnsNull()
    {
        Assert.That(new LiveSellBook().Get(Key), Is.Null);
    }

    [Test]
    public void Live_Decrement_ReducesCount_ButStopsAtZero()
    {
        var book = new LiveSellBook();
        book.Set(Key, 12m, 1);

        book.Decrement(Key);
        Assert.That(book.Get(Key), Is.EqualTo((12m, 0)));

        book.Decrement(Key);
        Assert.That(book.Get(Key)!.Value.Count, Is.EqualTo(0));
    }

    [Test]
    public void Live_RemoveAndClear_DropEntries()
    {
        var book = new LiveSellBook();
        book.Set(Key, 12m, 1);
        book.Set(Other, 1m, 1);

        book.Remove(Key);
        Assert.That(book.Get(Key), Is.Null);
        Assert.That(book.Entries(), Has.Count.EqualTo(1));

        book.Clear();
        Assert.That(book.Entries(), Is.Empty);
    }

    [Test]
    public void Simulated_Snapshot_IsIsolatedPerOperator()
    {
        var book = new SimulatedSellBook();
        book.Set(Key, 12m);

        Assert.That(book.Snapshot(OperatorId.Tm)[Key], Is.EqualTo(12m));
        Assert.That(book.Snapshot(OperatorId.Steam), Is.Empty);
    }

    [Test]
    public void Simulated_Snapshot_KeepsSubVenuesApart()
    {
        var book = new SimulatedSellBook();
        book.Set(Key, 12m);
        book.Set(new ItemKey(OperatorId.Tm, Hash, TestOperator.OtherSubVenue), 30m);

        Assert.That(book.Snapshot(OperatorId.Tm), Has.Count.EqualTo(2));
    }

    [Test]
    public void Simulated_RemoveAndClear_DropListings()
    {
        var book = new SimulatedSellBook();
        book.Set(Key, 12m);

        book.Remove(Key);
        Assert.That(book.Snapshot(OperatorId.Tm), Is.Empty);

        book.Set(Key, 12m);
        book.Clear();
        Assert.That(book.Snapshot(OperatorId.Tm), Is.Empty);
    }
}