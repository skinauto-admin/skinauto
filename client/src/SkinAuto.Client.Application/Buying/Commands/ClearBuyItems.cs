using SkinAuto.Client.Application.Ports;

namespace SkinAuto.Client.Application.Buying.Commands;

public sealed class ClearBuyItemsHandler(IBuyItemStore store)
{
    public Task<int> HandleAsync(CancellationToken cancellationToken = default) => store.ClearAsync(cancellationToken);
}