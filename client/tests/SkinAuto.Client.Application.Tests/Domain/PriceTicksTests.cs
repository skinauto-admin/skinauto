using SkinAuto.Client.Domain.Trading;

namespace SkinAuto.Client.Application.Tests.Domain;

public class PriceTicksTests
{
    // A venue that states no tick must have its prices left alone - and must not divide by zero on the way.
    [Test]
    public void WithoutATick_PricesPassThroughUntouched()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(PriceTicks.Down(224.5m, 0m), Is.EqualTo(224.5m));
            Assert.That(PriceTicks.Up(224.5m, 0m), Is.EqualTo(224.5m));
            Assert.That(PriceTicks.Between(224.5m, 200m, 240m, 0m), Is.EqualTo(224.5m));
        }
    }

    [Test]
    public void OnATick_RoundsEachWay()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(PriceTicks.Down(224.5m, 1m), Is.EqualTo(224m));
            Assert.That(PriceTicks.Up(224.5m, 1m), Is.EqualTo(225m));
            Assert.That(PriceTicks.Down(224m, 1m), Is.EqualTo(224m));
            Assert.That(PriceTicks.Up(224m, 1m), Is.EqualTo(224m));
        }
    }

    [Test]
    public void NegativeTick_IsTreatedAsNoTick()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(PriceTicks.Down(224.5m, -1m), Is.EqualTo(224.5m));
            Assert.That(PriceTicks.Up(224.5m, -1m), Is.EqualTo(224.5m));
        }
    }

    [Test]
    public void FractionalTick_RoundsToItsMultiples()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(PriceTicks.Down(1.237m, 0.01m), Is.EqualTo(1.23m));
            Assert.That(PriceTicks.Up(1.231m, 0.01m), Is.EqualTo(1.24m));
            Assert.That(PriceTicks.Down(1.23m, 0.01m), Is.EqualTo(1.23m));
            Assert.That(PriceTicks.Up(1.23m, 0.01m), Is.EqualTo(1.23m));
        }
    }

    [Test]
    public void ZeroPrice_StaysZero()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(PriceTicks.Down(0m, 1m), Is.Zero);
            Assert.That(PriceTicks.Up(0m, 1m), Is.Zero);
        }
    }

    [Test]
    public void Between_PrefersRoundingDown_WhenThatStaysAboveTheFloor()
    {
        Assert.That(PriceTicks.Between(224.5m, 200m, 240m, 1m), Is.EqualTo(224m));
    }

    [Test]
    public void Between_DownOnTheFloorExactly_IsAccepted()
    {
        Assert.That(PriceTicks.Between(200.5m, 200m, 240m, 1m), Is.EqualTo(200m));
    }

    [Test]
    public void Between_DownWouldCrossTheFloor_RoundsUpInstead()
    {
        Assert.That(PriceTicks.Between(200.5m, 200.2m, 240m, 1m), Is.EqualTo(201m));
    }

    [Test]
    public void Between_UpOnTheCeilingExactly_IsAccepted()
    {
        Assert.That(PriceTicks.Between(200.5m, 200.2m, 201m, 1m), Is.EqualTo(201m));
    }

    // Both neighbouring ticks sit outside the user's bounds, so any price would break one of them.
    [Test]
    public void Between_NoTickInsideTheBounds_IsNull()
    {
        Assert.That(PriceTicks.Between(200.5m, 200.2m, 200.8m, 1m), Is.Null);
    }
}