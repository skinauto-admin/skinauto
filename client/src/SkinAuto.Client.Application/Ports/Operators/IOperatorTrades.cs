using SkinAuto.Client.Application.Sending;

namespace SkinAuto.Client.Application.Ports.Operators;

// Trades the venue says it is waiting on. A Steam confirmation is matched against these so the bot approves the
// trade it actually initiated rather than blind-approving whatever Steam happens to be holding.
public interface IOperatorTrades
{
    Task<IReadOnlyList<ExpectedTrade>> GetExpectedTradesAsync(CancellationToken cancellationToken = default);
}