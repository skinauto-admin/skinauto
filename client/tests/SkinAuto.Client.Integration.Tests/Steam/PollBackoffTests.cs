using SkinAuto.Client.Infrastructure.Steam;

namespace SkinAuto.Client.Integration.Tests.Steam;

public sealed class PollBackoffTests
{
    [TestCase(0, 5)]
    [TestCase(1, 10)]
    [TestCase(2, 20)]
    [TestCase(5, 160)]
    [TestCase(6, 300)]
    [TestCase(50, 300)]
    public void After_DoublesPerFailedPass_AndCapsAtFiveMinutes(int consecutiveFailures, int seconds)
    {
        Assert.That(PollBackoff.After(TimeSpan.FromSeconds(5), consecutiveFailures), Is.EqualTo(TimeSpan.FromSeconds(seconds)));
    }

    [Test]
    public void After_ALongerInterval_ReachesTheSameCap()
    {
        Assert.That(PollBackoff.After(TimeSpan.FromSeconds(20), 4), Is.EqualTo(PollBackoff.Max));
    }
}