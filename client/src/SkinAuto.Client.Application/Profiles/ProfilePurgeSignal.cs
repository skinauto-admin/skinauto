namespace SkinAuto.Client.Application.Profiles;

// Lets a delete start its market cleanup now rather than at the purge's next scheduled pass.
public sealed class ProfilePurgeSignal
{
    private readonly SemaphoreSlim _wake = new(0, 1);

    public void Wake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // Already woken; one pending pass covers every delete since.
        }
    }

    /// True when woken, false when the interval ran out.
    public Task<bool> WaitAsync(TimeSpan interval, CancellationToken cancellationToken) => _wake.WaitAsync(interval, cancellationToken);
}