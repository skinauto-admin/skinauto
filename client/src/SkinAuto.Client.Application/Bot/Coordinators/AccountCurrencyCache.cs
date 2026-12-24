using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Bot.Coordinators;

// What a venue last said this profile's account is priced in. Per profile, not per venue alone: two profiles are two
// market accounts, and one of them reading the other's currency prices real orders in the wrong unit.
public sealed class AccountCurrencyCache(TimeProvider time)
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10);

    private readonly Dictionary<OperatorId, (Currency Currency, DateTimeOffset ExpiresAt)> _detected = [];

    public Currency? Get(OperatorId @operator)
    {
        lock (_detected)
        {
            return _detected.TryGetValue(@operator, out var entry) && time.GetUtcNow() < entry.ExpiresAt
                ? entry.Currency
                : null;
        }
    }

    public void Set(OperatorId @operator, Currency currency)
    {
        lock (_detected)
        {
            _detected[@operator] = (currency, time.GetUtcNow() + Ttl);
        }
    }

    public void Clear()
    {
        lock (_detected)
        {
            _detected.Clear();
        }
    }
}