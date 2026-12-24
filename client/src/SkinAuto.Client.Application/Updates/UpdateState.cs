namespace SkinAuto.Client.Application.Updates;

public sealed record AvailableUpdate(string Version, string? Notes);

public sealed class UpdateState
{
    private readonly Lock _gate = new();
    private AvailableUpdate? _current;

    public event Action? Changed;

    public AvailableUpdate? Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public AvailableUpdate? Set(AvailableUpdate? update)
    {
        AvailableUpdate? previous;
        lock (_gate)
        {
            previous = _current;
            _current = update;
        }

        if (previous != update)
        {
            Changed?.Invoke();
        }

        return previous;
    }
}