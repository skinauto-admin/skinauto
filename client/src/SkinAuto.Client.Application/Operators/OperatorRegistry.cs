using Microsoft.Extensions.Logging;
using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Operators;

public sealed class OperatorRegistry(IEnumerable<IOperator> operators, OperatorConfigs configs, ILogger<OperatorRegistry> logger) : IOperatorRegistry
{
    public IReadOnlyList<IOperator> All { get; } = [.. operators];

    public IOperator Get(OperatorId id) =>
        All.FirstOrDefault(o => o.Id == id)
        ?? throw new DomainException(new DomainError($"No operator is registered for {id}."));

    public IOperator? Resolve(Uri itemLink)
    {
        var owners = All.Where(o => o.Owns(itemLink)).ToList();
        if (owners.Count > 1)
        {
            throw new DomainException(new DomainError(
                $"Operators {string.Join(", ", owners.Select(o => o.Id))} all claim this link; exactly one must own a host."));
        }

        return owners.FirstOrDefault();
    }

    public async Task<IReadOnlyList<IOperator>> ReadyAsync(CancellationToken cancellationToken = default)
    {
        var ready = new List<IOperator>();
        foreach (var op in All)
        {
            try
            {
                if ((await configs.ForAsync(op, cancellationToken)).Enabled && (await op.CheckReadinessAsync(cancellationToken)).IsReady)
                {
                    ready.Add(op);
                }
            }
            // One broken venue must not hide the healthy ones, so it degrades to "not ready" instead of throwing.
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.ReadinessCheckFailed(op.Id, e);
            }
        }

        return ready;
    }
}