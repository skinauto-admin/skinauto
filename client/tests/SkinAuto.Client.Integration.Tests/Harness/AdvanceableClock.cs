namespace SkinAuto.Client.Integration.Tests.Harness;

// Behaviour worth testing against a clock here is about a window having elapsed, which TimeProvider.System cannot be made to do.
public sealed class AdvanceableClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now = _now.Add(by);
}