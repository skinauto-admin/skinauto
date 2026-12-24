using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Bot.State;

internal sealed class BotState : IBotState
{
    // A venue is called unreachable only after this many passes in a row fail. One is not evidence: the markets answer
    // a 502 now and then and the very next pass succeeds, and surfacing that spikes the card to "$0.00 unreachable" and
    // writes a row the user has to interpret, for a blip they could not act on anyway. Matches the server heartbeat,
    // which also waits for a second miss before saying anything.
    private const int FailedPassesBeforeUnreachable = 2;

    private readonly Lock _gate = new();
    private readonly HashSet<OperatorId> _passed = [];
    private readonly Dictionary<OperatorId, int> _consecutiveFailures = [];
    private readonly HashSet<OperatorId> _failing = [];
    private bool _buying;
    private bool _selling;
    private DateTimeOffset? _lastEventAt;

    public event Action? Changed;

    public BotStatus Current
    {
        get
        {
            lock (_gate)
            {
                return new BotStatus(_buying, _selling, _lastEventAt);
            }
        }
    }

    public void StartBuying() => SetBuying(true);

    public void StopBuying() => SetBuying(false);

    public void StartSelling() => SetSelling(true);

    public void StopSelling() => SetSelling(false);

    private void SetBuying(bool buying)
    {
        lock (_gate)
        {
            _buying = buying;
            ForgetVenueStateIfStopped();
        }

        Changed?.Invoke();
    }

    private void SetSelling(bool selling)
    {
        lock (_gate)
        {
            _selling = selling;
            ForgetVenueStateIfStopped();
        }

        Changed?.Invoke();
    }

    // A stopped bot has no venue state worth keeping: a failure from the last run says nothing about the next one, and
    // reporting it would have the card claim something is wrong with a venue nothing is currently touching.
    private void ForgetVenueStateIfStopped()
    {
        if (_buying || _selling)
        {
            return;
        }

        _passed.Clear();
        _consecutiveFailures.Clear();
        _failing.Clear();
    }

    public bool ReportVenueFailed(OperatorId venue)
    {
        bool newlyFailing;
        lock (_gate)
        {
            var failures = _consecutiveFailures.GetValueOrDefault(venue) + 1;
            _consecutiveFailures[venue] = failures;
            newlyFailing = failures >= FailedPassesBeforeUnreachable && _failing.Add(venue);
        }

        if (newlyFailing)
        {
            Changed?.Invoke();
        }

        return newlyFailing;
    }

    public bool ReportVenuePassed(OperatorId venue)
    {
        bool recovered;
        lock (_gate)
        {
            _passed.Add(venue);
            _consecutiveFailures.Remove(venue);
            recovered = _failing.Remove(venue);
        }

        if (recovered)
        {
            Changed?.Invoke();
        }

        return recovered;
    }

    public VenueActivity ActivityFor(OperatorId venue)
    {
        lock (_gate)
        {
            return (_buying || _selling, _failing.Contains(venue), _passed.Contains(venue)) switch
            {
                (false, _, _) => VenueActivity.Idle,
                (_, true, _) => VenueActivity.Failing,
                (_, _, true) => VenueActivity.Working,
                _ => VenueActivity.Starting,
            };
        }
    }

    public void RecordListing()
    {
        lock (_gate)
        {
            _lastEventAt = DateTimeOffset.UtcNow;
        }

        Changed?.Invoke();
    }

    public void Reset()
    {
        lock (_gate)
        {
            _buying = false;
            _selling = false;
            _passed.Clear();
            _consecutiveFailures.Clear();
            _failing.Clear();
            _lastEventAt = null;
        }

        Changed?.Invoke();
    }
}