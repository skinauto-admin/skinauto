using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Application.Selling.Commands;

public sealed class ClearSellItemsHandler(ISellItemStore store)
{
    public Task<int> HandleAsync(CancellationToken cancellationToken = default) => store.ClearAsync(cancellationToken);
}