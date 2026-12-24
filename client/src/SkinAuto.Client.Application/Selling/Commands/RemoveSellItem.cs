using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Application.Selling.Commands;

public sealed class RemoveSellItemHandler(ISellItemStore store)
{
    public Task HandleAsync(Guid id, CancellationToken cancellationToken = default) =>
        store.RemoveAsync(id, cancellationToken);
}