using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Ports.Operators;

public interface IOperatorRegistry
{
    IReadOnlyList<IOperator> All { get; }

    IOperator Get(OperatorId id);

    // Null when nothing recognises the link; throws when two operators claim it, since guessing would file the
    // user's item under the wrong venue.
    IOperator? Resolve(Uri itemLink);

    Task<IReadOnlyList<IOperator>> ReadyAsync(CancellationToken cancellationToken = default);
}