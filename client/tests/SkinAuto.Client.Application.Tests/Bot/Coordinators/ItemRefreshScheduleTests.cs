using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Domain.Operators;
using System.Globalization;

namespace SkinAuto.Client.Application.Tests.Bot.Coordinators;

public class ItemRefreshScheduleTests
{
    private static readonly ItemKey Redline = new(OperatorId.Tm, "AK-47 | Redline", "Cs2");

    private static readonly ItemKey Asiimov = new(OperatorId.Tm, "AWP | Asiimov", "Cs2");

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(20);

    private sealed class StubTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static (ItemRefreshSchedule Schedule, StubTime Time) At(string utc)
    {
        var time = new StubTime(DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture));
        return (new ItemRefreshSchedule(time), time);
    }

    // An item nothing has quoted yet is due, which is what makes adding one mid-cycle take effect immediately instead of
    // waiting out an interval it was never part of.
    [Test]
    public void IsDue_AnItemNeverQuoted_IsDueNow()
    {
        var (schedule, _) = At("2026-09-13T10:00:00Z");

        Assert.That(schedule.IsDue(RefreshPurpose.Bid, Redline, Interval), Is.True);
    }

    [Test]
    public void IsDue_BeforeTheIntervalHasPassed_IsNotDue()
    {
        var (schedule, time) = At("2026-09-13T10:00:00Z");
        schedule.MarkQuoted(RefreshPurpose.Bid, Redline);

        time.Now = time.Now.AddSeconds(19);

        Assert.That(schedule.IsDue(RefreshPurpose.Bid, Redline, Interval), Is.False);
    }

    [Test]
    public void IsDue_OnceTheIntervalHasPassed_IsDueAgain()
    {
        var (schedule, time) = At("2026-09-13T10:00:00Z");
        schedule.MarkQuoted(RefreshPurpose.Bid, Redline);

        time.Now = time.Now.AddSeconds(20);

        Assert.That(schedule.IsDue(RefreshPurpose.Bid, Redline, Interval), Is.True);
    }

    // The same item is watched off both sides of the book for different reasons, so a sell sweep must not count as having
    // refreshed the bid that bought it.
    [Test]
    public void IsDue_QuotingForOnePurpose_LeavesTheOtherDue()
    {
        var (schedule, _) = At("2026-09-13T10:00:00Z");
        schedule.MarkQuoted(RefreshPurpose.Sell, Redline);

        Assert.That(schedule.IsDue(RefreshPurpose.Bid, Redline, Interval), Is.True);
    }

    [Test]
    public void Due_ReturnsOnlyWhatIsDue()
    {
        var (schedule, time) = At("2026-09-13T10:00:00Z");
        schedule.MarkQuoted(RefreshPurpose.Bid, Redline);
        time.Now = time.Now.AddSeconds(5);

        var due = schedule.Due(RefreshPurpose.Bid, [Redline, Asiimov], k => k, Interval);

        Assert.That(due, Is.EqualTo([Asiimov]));
    }

    // Oldest first, so a due set larger than the budget can serve drains evenly instead of favouring whoever the store
    // happened to list first.
    [Test]
    public void Due_OrdersTheOldestQuoteFirst()
    {
        var (schedule, time) = At("2026-09-13T10:00:00Z");
        schedule.MarkQuoted(RefreshPurpose.Bid, Asiimov);
        time.Now = time.Now.AddSeconds(5);
        schedule.MarkQuoted(RefreshPurpose.Bid, Redline);
        time.Now = time.Now.AddSeconds(20);

        var due = schedule.Due(RefreshPurpose.Bid, [Redline, Asiimov], k => k, Interval);

        Assert.That(due, Is.EqualTo([Asiimov, Redline]));
    }

    // The previous account's timings say nothing about the new one's items.
    [Test]
    public void Clear_MakesEverythingDueAgain()
    {
        var (schedule, _) = At("2026-09-13T10:00:00Z");
        schedule.MarkQuoted(RefreshPurpose.Bid, Redline);

        schedule.Clear();

        Assert.That(schedule.IsDue(RefreshPurpose.Bid, Redline, Interval), Is.True);
    }
}