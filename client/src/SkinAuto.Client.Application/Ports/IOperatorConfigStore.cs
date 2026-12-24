using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Ports;

// One implementation per venue, each owning its own table. Nothing queries across venues: a venue's settings are its
// own business, and the columns one venue needs are meaningless on another.
public interface IOperatorConfigStore
{
    OperatorId Operator { get; }

    Task<OperatorConfig?> FindAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(OperatorConfig config, CancellationToken cancellationToken = default);
}