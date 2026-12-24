namespace SkinAuto.Client.Application.Tests.Support;

// TimeProvider.System cannot be moved, and every behaviour worth testing against a clock here is about a window having
// elapsed rather than about wall-clock time. Microsoft's FakeTimeProvider would do the same job, but it is a package
// reference the repo does not otherwise need for two lines of state.
public sealed class AdvanceableClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now = _now.Add(by);
}