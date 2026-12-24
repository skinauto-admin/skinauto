namespace SkinAuto.Client.Infrastructure.Steam;

// How long a Sending poll waits before its next pass: its interval while healthy, doubling per consecutive failed pass up
// to five minutes, so a path that is broken for good stops knocking on Steam and the venue at full rate.
internal static class PollBackoff
{
    public static readonly TimeSpan Max = TimeSpan.FromMinutes(5);

    public static TimeSpan After(TimeSpan interval, int consecutiveFailures)
    {
        if (consecutiveFailures == 0)
        {
            return interval;
        }

        var scaled = interval * Math.Pow(2, Math.Min(consecutiveFailures, 6));
        return scaled < Max ? scaled : Max;
    }
}