using Microsoft.Extensions.Logging;
using SkinAuto.Client.Application.Bot.Coordinators;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Operators.Queries;

public sealed record OperatorStatusSnapshot(OperatorReadiness Readiness, decimal? Balance);

// The two venue calls behind a card: is the account usable, and what is in it. Both go to the market, which is why they
// run behind OperatorStatusCache rather than inside a page load.
public sealed class OperatorStatusCheck(
    IOperatorRegistry operators,
    OperatorConfigs configs,
    AccountCurrencySync currencySync,
    LastKnownBalances lastKnown,
    ILogger<OperatorStatusCheck> logger)
{
    public Task<OperatorReadiness> ReadinessAsync(OperatorId id, CancellationToken cancellationToken = default) =>
        ReadinessAsync(operators.Get(id), cancellationToken);

    // The last balance this run saw, so a card can show money while the fresh one is still out.
    public decimal? LastBalance(OperatorId id) => lastKnown.For(id);

    // Only for a venue that is usable and switched on: a paused one is not asked, since nobody is trading on it.
    public async Task<decimal?> BalanceAsync(OperatorId id, OperatorReadiness readiness, CancellationToken cancellationToken = default)
    {
        var venue = operators.Get(id);
        if (readiness is not { Configured: true, Problems.Count: 0 } || !(await configs.ForAsync(venue, cancellationToken)).Enabled)
        {
            return null;
        }

        return await BalanceAsync(venue, cancellationToken);
    }

    private async Task<OperatorReadiness> ReadinessAsync(IOperator venue, CancellationToken cancellationToken)
    {
        try
        {
            return await venue.CheckReadinessAsync(cancellationToken);
        }
        // A venue we cannot reach is a venue needing attention, not a page that fails to load. Logged, because otherwise
        // this is a dead end: the user is told to check their connection and nothing anywhere records what actually threw.
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.ReadinessFailed(venue.Id, e);
            return new OperatorReadiness(true, true, [new ReadinessProblem(
                "operators.unreachable", "Couldn't reach this market to check your account. Check your connection.")]);
        }
    }

    private async Task<decimal?> BalanceAsync(IOperator venue, CancellationToken cancellationToken)
    {
        if (venue is not IOperatorAccount account)
        {
            return null;
        }

        try
        {
            var balance = await account.GetBalanceAsync(cancellationToken);
            await currencySync.EnsureAsync(venue, cancellationToken);
            return lastKnown.Remember(venue.Id, balance.Amount);
        }
        // A balance we could not fetch is not an error: the last one this run saw stands in, or a blank if there is none.
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return lastKnown.For(venue.Id);
        }
    }
}