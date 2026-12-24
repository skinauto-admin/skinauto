using SkinAuto.Client.Domain.Operators;
using System.Collections.Concurrent;

namespace SkinAuto.Client.Application.Operators;

// The balance each venue last answered with, per profile, for this run. market.com regularly answers a balance call with a
// slow 500; without this the card and the Balance stat swapped the money for a description, which read as if the account
// had changed rather than as one check failing.
public sealed class LastKnownBalances
{
    private readonly ConcurrentDictionary<OperatorId, decimal> _balances = new();

    public decimal Remember(OperatorId venue, decimal balance) => _balances[venue] = balance;

    public decimal? For(OperatorId venue) => _balances.TryGetValue(venue, out var balance) ? balance : null;
}