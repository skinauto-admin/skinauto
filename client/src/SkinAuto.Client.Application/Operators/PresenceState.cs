using SkinAuto.Client.Application.Ports.Operators;
using SkinAuto.Client.Domain.Operators;
using System.Collections.Concurrent;

namespace SkinAuto.Client.Application.Operators;

// What the last online ping actually did, per venue. Readiness needs it to tell two states apart that look identical in
// the market's answer: "nobody has pinged yet", which is normal before the bot starts and must not read as a fault, and
// "the ping ran and failed", which is the only one worth putting in front of the user.
// Per profile, because presence is per market account.
public sealed class PresenceState
{
    private readonly ConcurrentDictionary<OperatorId, PresencePing> _last = new();
    private readonly ConcurrentDictionary<OperatorId, PresencePing> _heard = new();

    // A doubtful refusal counts only once the ping before it was doubtful too; until then the venue keeps what it last
    // counted. Returns what now counts, null while nothing does.
    public PresencePing? Record(OperatorId venue, PresencePing ping)
    {
        var previous = _heard.GetValueOrDefault(venue);
        _heard[venue] = ping;
        if (ping.Result != PresenceResult.Doubtful)
        {
            _last[venue] = ping;
        }
        else if (previous?.Result == PresenceResult.Doubtful)
        {
            _last[venue] = ping with { Result = PresenceResult.Rejected };
        }

        return Last(venue);
    }

    public PresencePing? Last(OperatorId venue) => _last.GetValueOrDefault(venue);

    public void Clear()
    {
        _last.Clear();
        _heard.Clear();
    }
}